using AIEngineeringPlatform.Agents.Specs;
using AIEngineeringPlatform.Agents.Workflows;
using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Integrations;
using AIEngineeringPlatform.Core.Specifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Agents.Automation;

/// <summary>
/// Executa o desenvolvimento das specs que um Tech Lead iniciou no painel, uma por vez. Não existe coluna do
/// Jira que dispare isto: a fila é o banco, e só entra nela uma spec aprovada, íntegra e iniciada.
/// </summary>
/// <remarks>
/// A execução é ligada à spec assim que é criada. Se a plataforma cair no meio, a spec não é executada de novo
/// sozinha: um Tech Lead decide, no painel, se tenta outra vez.
/// </remarks>
public sealed class DevelopmentWorker(
    IServiceScopeFactory scopeFactory,
    IWorkItemTracker tracker,
    DevelopmentSignal signal,
    IOptions<AutomationOptions> options,
    SquadAutomationStatus status,
    ILogger<DevelopmentWorker> logger) : BackgroundService
{
    private const int QueueSize = 20;

    /// <summary>Tempo para atualizar o card depois da execução, quando a plataforma já pode estar encerrando.</summary>
    private static readonly TimeSpan WrapUpTimeout = TimeSpan.FromSeconds(60);

    /// <summary>Quanto tempo uma spec que não pôde ser iniciada fica de fora antes de uma nova tentativa.</summary>
    private static readonly TimeSpan SkipDuration = TimeSpan.FromMinutes(15);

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

        status.Start(settings);
        logger.LogInformation("Desenvolvimento ligado: executa as specs iniciadas no painel, uma por vez.");

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                if (await NextAsync(stoppingToken) is { } next)
                {
                    await ProcessAsync(next, settings, stoppingToken);
                    continue;
                }

                await signal.WaitAsync(TimeSpan.FromSeconds(settings.PollIntervalSeconds), stoppingToken);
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

    private async Task<SpecificationSummary?> NextAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var queue = (await scope.ServiceProvider.GetRequiredService<ISpecificationRepository>()
                    .ListAsync(QueueSize, [SpecificationStatus.InDevelopment], stoppingToken))
                .Where(summary => summary.ExecutionId is null)
                .OrderBy(summary => summary.UpdatedAt)
                .ToList();
            status.RecordPoll(queue.Select(Card).ToList());
            return queue.FirstOrDefault(summary => !status.IsSkipped(summary.WorkItemKey, SkipDuration));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (status.RecordError($"Não foi possível ler a fila de desenvolvimento: {exception.Message}"))
            {
                logger.LogError(exception, "Não foi possível ler a fila de desenvolvimento.");
            }

            return null;
        }
    }

    private async Task ProcessAsync(SpecificationSummary next, AutomationOptions settings, CancellationToken stoppingToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var specifications = scope.ServiceProvider.GetRequiredService<ISpecificationRepository>();
        var specification = await specifications.FindAsync(next.Id, stoppingToken);
        if (specification is not { Status: SpecificationStatus.InDevelopment, ExecutionId: null })
        {
            return;
        }

        FeatureDeliveryRequest request;
        try
        {
            // Confere de novo, na hora de executar, que o conteúdo é o assinado.
            request = FeatureDeliveryRequest.FromApprovedSpecification(specification, specification.CurrentRevision!);
        }
        catch (SpecificationRuleException exception)
        {
            var card = Card(next);
            status.Skip(card, exception.Message);
            logger.LogError("A spec {SpecificationId} não pôde ir para o desenvolvimento: {Error}", specification.Id, exception.Message);
            await CommentAsync(card.Key, new WorkItemComment($"O desenvolvimento não começou: {exception.Message}"));
            return;
        }

        var workItem = request.WorkItem!;
        status.Begin(workItem, specification.Repository);
        logger.LogInformation("{Key}: desenvolvimento iniciado por {User} com a revisão {Revision}.",
            workItem.Key, specification.StartedByName, request.Spec!.RevisionNumber);

        Execution? execution = null;
        try
        {
            execution = await scope.ServiceProvider.GetRequiredService<FeatureDeliveryService>().RunAsync(
                request,
                status.RecordStep,
                stoppingToken,
                onStarted: async started =>
                {
                    specification.AttachExecution(started.Id);
                    await specifications.SaveChangesAsync(CancellationToken.None);
                });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // O serviço trata as falhas da execução. Isto cobre o que acontece antes dela, como a criação dos agentes.
            logger.LogError(exception, "Erro ao iniciar a execução de {Key}.", workItem.Key);
            await MoveToFailureAsync(workItem, settings, $"A AI Squad não conseguiu iniciar a execução: {exception.Message}", null);
            status.End(AutomationEventKind.Failure, $"{workItem.Key} falhou antes da primeira etapa: {exception.Message}", workItem.Url);
            return;
        }

        await ConcludeAsync(workItem, execution, settings);
    }

    /// <summary>Com PR, o próprio serviço já moveu o card para validação e comentou. Aqui ficam os outros desfechos.</summary>
    private async Task ConcludeAsync(WorkItem card, Execution execution, AutomationOptions settings)
    {
        const string retry = " Um Tech Lead que assinou a spec pode tentar de novo no painel.";
        switch (execution)
        {
            case { Status: ExecutionStatus.Completed, PullRequestUrl: { } pullRequestUrl }:
                logger.LogInformation("{Key} concluído: {PullRequest}", card.Key, pullRequestUrl);
                status.End(AutomationEventKind.Success, $"{card.Key} entregue: pull request aberto e card em validação.", pullRequestUrl);
                break;

            case { Status: ExecutionStatus.Completed }:
                await MoveToFailureAsync(card, settings,
                    "A AI Squad concluiu a execução sem alterar nenhum arquivo, então não abriu pull request." + retry, execution);
                status.End(AutomationEventKind.Failure, $"{card.Key} terminou sem alterações.", card.Url);
                break;

            case { Status: ExecutionStatus.Cancelled }:
                await MoveToFailureAsync(card, settings, "A plataforma foi encerrada durante a execução." + retry, execution);
                status.End(AutomationEventKind.Info, $"{card.Key} interrompido pelo encerramento da plataforma.", card.Url);
                break;

            default:
                var failedStep = execution.AgentExecutions.LastOrDefault(step => step.Status == ExecutionStatus.Failed)?.AgentId;
                var where = failedStep is null ? "antes das etapas" : $"na etapa {failedStep}";
                var error = execution.ErrorMessage ?? "erro não informado";
                var pullRequest = execution.PullRequestUrl is { } url ? $" O pull request já tinha sido aberto: {url}." : string.Empty;
                await MoveToFailureAsync(card, settings, $"A AI Squad não concluiu o card. Falha {where}: {error}{pullRequest}" + retry, execution);
                status.End(AutomationEventKind.Failure, $"{card.Key} falhou {where}: {error}", card.Url);
                break;
        }
    }

    private async Task MoveToFailureAsync(WorkItem card, AutomationOptions settings, string message, Execution? execution)
    {
        using var timeout = new CancellationTokenSource(WrapUpTimeout);
        try
        {
            await tracker.MoveToAsync(card.Key, settings.FailureStatus, "Automation:FailureStatus", timeout.Token);
        }
        catch (Exception exception) when (exception is IntegrationException or OperationCanceledException)
        {
            status.RecordError($"Não foi possível mover {card.Key} para \"{settings.FailureStatus}\": {exception.Message}");
            logger.LogError("Não foi possível mover {Key} para {Status}: {Error}", card.Key, settings.FailureStatus, exception.Message);
        }

        await CommentAsync(card.Key, new WorkItemComment(
            message,
            SectionTitle: execution is null ? null : "Consumo da execução",
            SectionItems: execution is null ? null : UsageReport.Lines(execution)));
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

    private static WorkItem Card(SpecificationSummary summary) =>
        new(summary.WorkItemKey, summary.Title, string.Empty, [], string.Empty, summary.WorkItemUrl);
}
