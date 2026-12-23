namespace AIEngineeringPlatform.Core.Executions;

public interface IExecutionRepository
{
    Task AddAsync(Execution execution, CancellationToken cancellationToken = default);

    /// <summary>Persiste as alterações das execuções adicionadas por este repositório.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<Execution?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Execuções mais recentes primeiro, sem o conteúdo das etapas.</summary>
    Task<IReadOnlyList<ExecutionSummary>> ListRecentAsync(int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Execuções mais recentes primeiro, com as etapas, para o painel. Sem as entradas das etapas; das saídas,
    /// só as das revisões, de onde vem o parecer.
    /// </summary>
    Task<IReadOnlyList<ExecutionOverview>> ListOverviewAsync(int limit, CancellationToken cancellationToken = default);
}

public sealed record ExecutionOverview(
    Guid Id,
    string OriginalRequest,
    ExecutionStatus Status,
    string? ErrorMessage,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string? Repository,
    string? CommitSha,
    string? WorkItemKey,
    string? PullRequestUrl,
    bool? PullRequestIsDraft,
    IReadOnlyList<StepOverview> Steps)
{
    public bool IsSimulated => Steps.Any(step => step.IsSimulated);

    public TokenUsage TotalUsage => TokenUsage.Sum(Steps.Select(step => step.Usage));
}

/// <param name="StepId">Id da etapa (ver StepIds).</param>
/// <param name="ReviewOutput">Saída bruta, só nas etapas de revisão.</param>
public sealed record StepOverview(
    int Sequence,
    string StepId,
    string Provider,
    string Model,
    bool IsSimulated,
    ExecutionStatus Status,
    string? ErrorMessage,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    TokenUsage Usage,
    string? ReviewOutput);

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
