namespace AIEngineeringPlatform.Core.Specifications;

/// <summary>
/// Registro de auditoria da spec. Só é incluído, nunca alterado nem apagado: o banco recusa UPDATE e DELETE
/// nessa tabela.
/// </summary>
public sealed class SpecAuditEvent
{
    private SpecAuditEvent()
    {
    }

    public Guid Id { get; private set; }

    public Guid SpecificationId { get; private set; }

    /// <summary>Ordem do evento na spec, a partir de 1.</summary>
    public int Sequence { get; private set; }

    public SpecAuditKind Kind { get; private set; }

    public string ActorId { get; private set; } = string.Empty;

    public string ActorName { get; private set; } = string.Empty;

    /// <summary>Revisão atual no momento do evento. Nula antes da primeira.</summary>
    public int? RevisionNumber { get; private set; }

    public string Details { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    internal static SpecAuditEvent Create(
        Guid specificationId, int sequence, SpecAuditKind kind, SpecActor actor, int? revisionNumber, string details) => new()
    {
        Id = Guid.CreateVersion7(),
        SpecificationId = specificationId,
        Sequence = sequence,
        Kind = kind,
        ActorId = actor.Id,
        ActorName = actor.Name,
        RevisionNumber = revisionNumber,
        Details = details,
        CreatedAt = DateTimeOffset.UtcNow,
    };
}
