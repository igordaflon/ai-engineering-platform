namespace AIEngineeringPlatform.Core.Specifications;

public interface ISpecificationRepository
{
    Task AddAsync(Specification specification, CancellationToken cancellationToken = default);

    /// <summary>A spec com revisões, perguntas, relatórios, assinaturas e auditoria, pronta para ser alterada.</summary>
    Task<Specification?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// A spec em andamento do card: nem descartada, nem já em desenvolvimento. Um card tem no máximo uma.
    /// </summary>
    Task<Specification?> FindActiveByWorkItemAsync(string workItemKey, CancellationToken cancellationToken = default);

    /// <summary>Specs em que a vez é de um agente, as mais antigas primeiro.</summary>
    Task<IReadOnlyList<Guid>> ListAwaitingAgentAsync(int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Specs com o desenvolvimento iniciado por um Tech Lead e ainda sem execução, as mais antigas primeiro.
    /// É a fila do desenvolvimento: fica no banco e sobrevive a um reinício da plataforma.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListPendingDevelopmentAsync(int limit, CancellationToken cancellationToken = default);

    /// <summary>Specs mais recentes primeiro, sem o conteúdo, para listas.</summary>
    Task<IReadOnlyList<SpecificationSummary>> ListAsync(
        int limit, IReadOnlyCollection<SpecificationStatus>? statuses = null, CancellationToken cancellationToken = default);

    /// <exception cref="SpecificationConcurrencyException">Outra pessoa alterou a spec desde que ela foi lida.</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed record SpecificationSummary(
    Guid Id,
    string WorkItemKey,
    string WorkItemUrl,
    string Title,
    string Repository,
    SpecificationStatus Status,
    Criticality? Criticality,
    int RevisionNumber,
    int OpenQuestions,
    IReadOnlyList<PlatformRole> ValidApprovalRoles,
    Guid? ExecutionId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
