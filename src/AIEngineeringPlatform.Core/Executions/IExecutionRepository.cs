namespace AIEngineeringPlatform.Core.Executions;

public interface IExecutionRepository
{
    Task AddAsync(Execution execution, CancellationToken cancellationToken = default);

    /// <summary>Persiste as alterações das execuções adicionadas por este repositório.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<Execution?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Execuções mais recentes primeiro, sem o conteúdo das etapas.</summary>
    Task<IReadOnlyList<ExecutionSummary>> ListRecentAsync(int limit, CancellationToken cancellationToken = default);
}

public sealed record ExecutionSummary(
    Guid Id,
    string WorkflowName,
    string OriginalRequest,
    ExecutionStatus Status,
    DateTimeOffset CreatedAt,
    int CompletedAgents,
    int TotalAgents,
    bool IsSimulated,
    string? WorkItemKey = null);
