using AIEngineeringPlatform.Agents.Workflows;
using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Integrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Agents.Automation;

/// <summary>
/// Consome a coluna "Pronto para IA": pega o card do topo, move para "Em desenvolvimento", roda o workflow
/// e, se ele não terminar num PR, move o card para "Falha na IA" com um comentário. Um card por vez.
/// </summary>
/// <remarks>
/// O card sai da fila antes da execução. É isso que impede que ele seja pego de novo, inclusive por outra
/// instância da plataforma, e que mostra no quadro que a squad está trabalhando nele.
/// </remarks>
public sealed class SquadQueueWorker(
    IServiceScopeFactory scopeFactory,
    IWorkItemTracker tracker,
    IOptions<AutomationOptions> options,
    SquadAutomationStatus status,
    ILogger<SquadQueueWorker> logger) : BackgroundService
{
    /// <summary>Quanto tempo um card que não pôde ser iniciado fica de fora antes de uma nova tentativa.</summary>
    private static readonly TimeSpan SkipDuration = TimeSpan.FromMinutes(15);

    /// <summary>Tempo para atualizar o card depois da execução, quando a plataforma já pode estar encerrando.</summary>
    private static readonly TimeSpan WrapUpTimeout = TimeSpan.FromSeconds(60);

    private const int QueueSize = 20;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (settings.Validate() is { Count: > 0 } errors)
        {
            var reason = "Automação desligada. " + string.Join(" ", errors);
            status.Disable(reason);
            logger.LogError("{Reason}", reason);
            return;
        }

        var projects = settings.Repositories.Keys.Select(key => key.ToUpperInvariant()).ToList();
        status.Start(settings);
        logger.LogInformation(
            "Automação iniciada: cards em \"{Status}\" dos projetos {Projects}, consultados a cada {Interval} s.",
            settings.ReadyStatus, string.Join(", ", projects), settings.PollIntervalSeconds);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                if (await NextCardAsync(projects, settings, stoppingToken) is { } card)
                {
                    await ProcessAsync(card, settings, stoppingToken);
                    continue;
                }

                await Task.Delay(TimeSpan.FromSeconds(settings.PollIntervalSeconds), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Encerramento da plataforma.
        }
        finally
        {
            status.Stop();
        }
    }

    private async Task<WorkItem?> NextCardAsync(List<string> projects, AutomationOptions settings, CancellationToken stoppingToken)
    {
        try
        {
            var queue = await tracker.SearchByStatusAsync(projects, settings.ReadyStatus, QueueSize, stoppingToken);
            status.RecordPoll(queue);
            return queue.FirstOrDefault(card => !status.IsSkipped(card.Key, SkipDuration));
        }
        catch (IntegrationException exception)
        {
            // O mesmo erro a cada consulta não precisa encher o terminal: ele continua no painel.
            var level = status.RecordError(exception.Message) ? LogLevel.Warning : LogLevel.Debug;
            logger.Log(level, "Não foi possível consultar a fila no Jira: {Error}", exception.Message);
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Resposta fora do formato esperado: a automação continua, em vez de derrubar o serve.
            if (status.RecordError($"Resposta inesperada do Jira na consulta da fila: {exception.Message}"))
            {
                logger.LogError(exception, "Resposta inesperada do Jira na consulta da fila.");
            }

            return null;
        }
    }

    private async Task ProcessAsync(WorkItem card, AutomationOptions settings, CancellationToken stoppingToken)
    {
        var repository = settings.Repositories
            .First(pair => string.Equals(pair.Key, card.ProjectKey, StringComparison.OrdinalIgnoreCase)).Value;
        status.Begin(card, repository);
        logger.LogInformation("{Key} saiu da fila: {Title}", card.Key, card.Title);

        try
        {
            await tracker.MoveToAsync(card.Key, settings.InProgressStatus, "Automation:InProgressStatus", stoppingToken);
        }
        catch (IntegrationException exception)
        {
            // Sem a transição, o card continuaria na fila e seria pego de novo a cada consulta.
            status.Skip(card, exception.Message);
            status.End(AutomationEventKind.Failure, $"{card.Key} ficou em \"{settings.ReadyStatus}\" e será tentado de novo mais tarde.", card.Url);
            logger.LogWarning("{Key} não pôde ser iniciado: {Error}", card.Key, exception.Message);
            return;
        }

        await CommentAsync(card.Key, new WorkItemComment(
            "A AI Squad começou a trabalhar neste card: requisitos, arquitetura, implementação, testes e revisão."
            + (settings.DashboardUrl is { Length: > 0 } ? " Acompanhe pelo" : string.Empty),
            settings.DashboardUrl is { Length: > 0 } ? "painel" : null,
            DashboardLink(settings, null)));

        Execution? execution = null;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            execution = await scope.ServiceProvider.GetRequiredService<FeatureDeliveryService>()
                .RunAsync(FeatureDeliveryRequest.FromWorkItem(card, repository), status.RecordStep, stoppingToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // O serviço trata as falhas da execução. Isto cobre o que acontece antes dela, como a criação dos agentes.
            logger.LogError(exception, "Erro ao iniciar a execução do card {Key}.", card.Key);
            await MoveToFailureAsync(card, settings, $"A AI Squad não conseguiu iniciar a execução: {exception.Message}", null);
            status.End(AutomationEventKind.Failure, $"{card.Key} falhou antes da primeira etapa: {exception.Message}", card.Url);
            return;
        }

        await ConcludeAsync(card, execution, settings);
    }

    /// <summary>
    /// Com PR, o próprio serviço já moveu o card para validação e comentou. Aqui ficam os outros desfechos.
    /// </summary>
    private async Task ConcludeAsync(WorkItem card, Execution execution, AutomationOptions settings)
    {
        switch (execution)
        {
            case { Status: ExecutionStatus.Completed, PullRequestUrl: { } pullRequestUrl }:
                logger.LogInformation("{Key} concluído: {PullRequest}", card.Key, pullRequestUrl);
                status.End(AutomationEventKind.Success, $"{card.Key} entregue: pull request aberto e card em validação.", pullRequestUrl);
                break;

            case { Status: ExecutionStatus.Completed }:
                await MoveToFailureAsync(
                    card, settings,
                    "A AI Squad concluiu a execução sem alterar nenhum arquivo, então não abriu pull request. "
                    + "Revise a descrição e os critérios de aceite do card antes de devolvê-lo à fila.",
                    execution);
                status.End(AutomationEventKind.Failure, $"{card.Key} terminou sem alterações.", card.Url);
                break;

            case { Status: ExecutionStatus.Cancelled }:
                // Encerramento da plataforma: o card volta para a fila e é retomado na próxima vez.
                await MoveAsync(card.Key, settings.ReadyStatus, "Automation:ReadyStatus");
                await CommentAsync(card.Key, new WorkItemComment(
                    $"A plataforma foi encerrada durante a execução. O card voltou para \"{settings.ReadyStatus}\" e será retomado."));
                status.End(AutomationEventKind.Info, $"{card.Key} interrompido e devolvido à fila.", card.Url);
                break;

            default:
                var failedStep = execution.AgentExecutions.LastOrDefault(step => step.Status == ExecutionStatus.Failed)?.AgentId;
                var where = failedStep is null ? "antes das etapas" : $"na etapa {failedStep}";
                var error = execution.ErrorMessage ?? "erro não informado";
                var pullRequest = execution.PullRequestUrl is { } url ? $" O pull request já tinha sido aberto: {url}." : string.Empty;
                await MoveToFailureAsync(
                    card, settings, $"A AI Squad não concluiu o card. Falha {where}: {error}{pullRequest}", execution);
                status.End(AutomationEventKind.Failure, $"{card.Key} falhou {where}: {error}", card.Url);
                break;
        }
    }

    private async Task MoveToFailureAsync(WorkItem card, AutomationOptions settings, string message, Execution? execution)
    {
        await MoveAsync(card.Key, settings.FailureStatus, "Automation:FailureStatus");
        var hasLink = execution is not null && settings.DashboardUrl is { Length: > 0 };
        await CommentAsync(card.Key, new WorkItemComment(
            hasLink ? message + " Detalhes no" : message,
            hasLink ? "painel" : null,
            DashboardLink(settings, execution?.Id),
            execution is null ? null : "Consumo da execução",
            execution is null ? null : UsageReport.Lines(execution)));
    }

    /// <summary>Atualizações de desfecho: se falharem, ficam no log e no painel, e o card precisa ser movido à mão.</summary>
    private async Task MoveAsync(string key, string targetStatus, string setting)
    {
        using var timeout = new CancellationTokenSource(WrapUpTimeout);
        try
        {
            await tracker.MoveToAsync(key, targetStatus, setting, timeout.Token);
        }
        catch (Exception exception) when (exception is IntegrationException or OperationCanceledException)
        {
            status.RecordError($"Não foi possível mover {key} para \"{targetStatus}\": {exception.Message}");
            logger.LogError("Não foi possível mover {Key} para {Status}: {Error}", key, targetStatus, exception.Message);
        }
    }

    /// <summary>Comentários são complementares: uma falha só gera aviso.</summary>
    private async Task CommentAsync(string key, WorkItemComment comment)
    {
        using var timeout = new CancellationTokenSource(WrapUpTimeout);
        try
        {
            await tracker.AddCommentAsync(key, comment, timeout.Token);
        }
        catch (Exception exception) when (exception is IntegrationException or OperationCanceledException)
        {
            logger.LogWarning("Não foi possível comentar no card {Key}: {Error}", key, exception.Message);
        }
    }

    private static string? DashboardLink(AutomationOptions settings, Guid? executionId) =>
        settings.DashboardUrl is not { Length: > 0 } url ? null
        : executionId is { } id ? $"{url.TrimEnd('/')}/?execucao={id}"
        : url;
}
