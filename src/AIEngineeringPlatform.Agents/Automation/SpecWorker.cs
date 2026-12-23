using AIEngineeringPlatform.Agents.Specs;
using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Integrations;
using AIEngineeringPlatform.Core.Specifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Agents.Automation;

/// <summary>
/// Esteira da spec: transforma os cards de "Gerar spec" em specs e executa as etapas de agente pendentes
/// (rascunho, clarify e quality). Nada aqui escreve código: o desenvolvimento só começa pelo painel, depois
/// das assinaturas.
/// </summary>
public sealed class SpecWorker(
    IServiceScopeFactory scopeFactory,
    IWorkItemTracker tracker,
    SpecWorkItemNotifier notifier,
    SpecStageSignal signal,
    IOptions<AutomationOptions> options,
    ILogger<SpecWorker> logger) : BackgroundService
{
    private const int IntakeSize = 20;

    /// <summary>Etapas por ciclo, antes de olhar a coluna de novo. Uma spec com muitas etapas não segura as demais.</summary>
    private const int StagesPerCycle = 5;

    /// <summary>Quanto tempo um card que não pôde ser tratado fica de fora antes de uma nova tentativa.</summary>
    private static readonly TimeSpan SkipDuration = TimeSpan.FromMinutes(15);

    private readonly Dictionary<string, DateTimeOffset> _skipped = new(StringComparer.OrdinalIgnoreCase);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (settings.Validate() is { Count: > 0 } errors)
        {
            logger.LogError("Esteira da spec desligada. {Errors}", string.Join(" ", errors));
            return;
        }

        var projects = settings.Repositories.Keys.Select(key => key.ToUpperInvariant()).ToList();
        logger.LogInformation(
            "Esteira da spec iniciada: cards em \"{Status}\" dos projetos {Projects}.", settings.SpecRequestStatus, string.Join(", ", projects));

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var intake = await IntakeAsync(projects, settings, stoppingToken);
                var stages = await RunStagesAsync(stoppingToken);
                if (intake + stages == 0)
                {
                    await signal.WaitAsync(TimeSpan.FromSeconds(settings.PollIntervalSeconds), stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Encerramento da plataforma. Uma etapa interrompida continua no mesmo estado e é retomada depois.
        }
    }

    /// <returns>Quantos cards viraram spec.</returns>
    private async Task<int> IntakeAsync(List<string> projects, AutomationOptions settings, CancellationToken stoppingToken)
    {
        IReadOnlyList<WorkItem> cards;
        try
        {
            cards = await tracker.SearchByStatusAsync(projects, settings.SpecRequestStatus, IntakeSize, stoppingToken);
        }
        catch (IntegrationException exception)
        {
            logger.LogWarning("Não foi possível consultar \"{Status}\" no Jira: {Error}", settings.SpecRequestStatus, exception.Message);
            return 0;
        }

        var created = 0;
        foreach (var card in cards.Where(card => !IsSkipped(card.Key)))
        {
            var repository = settings.Repositories
                .FirstOrDefault(pair => string.Equals(pair.Key, card.ProjectKey, StringComparison.OrdinalIgnoreCase)).Value;
            if (repository is null)
            {
                continue;
            }

            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<SpecificationService>();
                var (specification, isNew) = await service.CreateFromWorkItemAsync(card, repository, stoppingToken);
                if (isNew)
                {
                    created++;
                    await notifier.NotifyCreatedAsync(specification);
                }
                else
                {
                    logger.LogInformation("{Key} já tem a spec {SpecificationId} em andamento; o card volta para a coluna dela.", card.Key, specification.Id);
                    await notifier.RealignAsync(specification);
                }

                // Se a transição falhou, o card continua em "Gerar spec": fica de fora por um tempo para não repetir a cada consulta.
                Skip(card.Key);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Não foi possível criar a spec de {Key}.", card.Key);
                Skip(card.Key);
            }
        }

        return created;
    }

    /// <returns>Quantas etapas foram executadas.</returns>
    private async Task<int> RunStagesAsync(CancellationToken stoppingToken)
    {
        IReadOnlyList<Guid> pending;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            pending = await scope.ServiceProvider.GetRequiredService<ISpecificationRepository>()
                .ListAwaitingAgentAsync(StagesPerCycle, stoppingToken);
        }

        var count = 0;
        foreach (var id in pending)
        {
            try
            {
                // Um escopo por etapa: a spec é lida de novo, com o que as pessoas fizeram enquanto isso.
                await using var scope = scopeFactory.CreateAsyncScope();
                var outcome = await scope.ServiceProvider.GetRequiredService<SpecificationService>().RunPendingStageAsync(id, stoppingToken);
                if (outcome is not null)
                {
                    count++;
                    await notifier.NotifyAsync(outcome.Specification, outcome.Before);
                }
            }
            catch (SpecificationConcurrencyException)
            {
                // Alguém alterou a spec durante a etapa (por exemplo, descartou). O resultado foi descartado; a
                // próxima consulta vê o estado novo.
                logger.LogInformation("A spec {SpecificationId} mudou durante a etapa; o resultado do agente foi descartado.", id);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Erro inesperado na etapa da spec {SpecificationId}.", id);
            }
        }

        return count;
    }

    private bool IsSkipped(string key) =>
        _skipped.TryGetValue(key, out var until) && until > DateTimeOffset.UtcNow;

    private void Skip(string key) => _skipped[key] = DateTimeOffset.UtcNow + SkipDuration;
}
