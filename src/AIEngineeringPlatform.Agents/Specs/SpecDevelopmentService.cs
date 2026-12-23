using AIEngineeringPlatform.Agents.Automation;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.Specifications;

namespace AIEngineeringPlatform.Agents.Specs;

/// <summary>
/// O único caminho para o desenvolvimento começar: um Tech Lead que assinou aciona "Iniciar" no painel. A spec
/// entra na fila do banco, e o <see cref="DevelopmentWorker"/> a executa.
/// </summary>
public sealed class SpecDevelopmentService(
    ISpecificationRepository specifications,
    IExecutionRepository executions,
    SpecWorkItemNotifier notifier,
    SquadAutomationStatus automation,
    DevelopmentSignal signal)
{
    /// <exception cref="SpecificationRuleException">A regra do domínio recusou o início.</exception>
    /// <exception cref="SpecificationConcurrencyException">Outra pessoa alterou a spec ao mesmo tempo.</exception>
    public async Task StartAsync(Guid specificationId, SpecActor actor, CancellationToken cancellationToken)
    {
        var specification = await FindAsync(specificationId, cancellationToken);
        var before = specification.Status;
        specification.Start(actor);
        await specifications.SaveChangesAsync(cancellationToken);
        await notifier.NotifyAsync(specification, before);
        signal.Wake();
    }

    /// <summary>Nova execução com a mesma revisão aprovada, depois de uma que falhou, foi cancelada ou não abriu PR.</summary>
    public async Task RetryAsync(Guid specificationId, SpecActor actor, CancellationToken cancellationToken)
    {
        var specification = await FindAsync(specificationId, cancellationToken);
        var previous = specification.ExecutionId is { } id ? await executions.FindAsync(id, cancellationToken) : null;
        specification.RetryDevelopment(actor, CanRetry(previous));
        await specifications.SaveChangesAsync(cancellationToken);
        signal.Wake();
    }

    /// <summary>
    /// A execução não entregou um PR e não está rodando agora. Uma execução "em andamento" que não é a atual da
    /// automação ficou órfã (a plataforma caiu no meio): também pode ser tentada de novo.
    /// </summary>
    public bool CanRetry(Execution? execution) => execution switch
    {
        null => true,
        { Status: ExecutionStatus.Failed or ExecutionStatus.Cancelled } => true,
        { Status: ExecutionStatus.Completed, PullRequestUrl: null } => true,
        { Status: ExecutionStatus.Running or ExecutionStatus.Pending } => automation.Snapshot().Current?.ExecutionId != execution.Id,
        _ => false,
    };

    private async Task<Specification> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await specifications.FindAsync(id, cancellationToken)
        ?? throw new SpecificationRuleException("A spec não existe.");
}

/// <summary>Acorda o <see cref="DevelopmentWorker"/> quando uma spec é iniciada, sem esperar a próxima consulta.</summary>
public sealed class DevelopmentSignal : WakeSignal;

/// <summary>
/// Acorda o <see cref="SpecWorker"/> quando uma pessoa devolve a spec a um agente (respostas enviadas, edição,
/// rejeição), sem esperar a próxima consulta ao Jira.
/// </summary>
public sealed class SpecStageSignal : WakeSignal;

/// <summary>Um aviso para um worker que dorme entre as consultas. Vários avisos seguidos valem por um.</summary>
public abstract class WakeSignal
{
    private readonly SemaphoreSlim _semaphore = new(0, 1);

    public void Wake()
    {
        try
        {
            _semaphore.Release();
        }
        catch (SemaphoreFullException)
        {
            // Já havia um aviso pendente.
        }
    }

    /// <returns>Se foi acordado antes do tempo.</returns>
    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => _semaphore.WaitAsync(timeout, cancellationToken);
}
