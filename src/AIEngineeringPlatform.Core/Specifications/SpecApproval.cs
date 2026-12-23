namespace AIEngineeringPlatform.Core.Specifications;

/// <summary>
/// Assinatura (aprovação ou rejeição) de uma pessoa, num papel, sobre uma revisão identificada pelo hash.
/// Ela vale enquanto o hash da revisão atual for o mesmo e ela não for invalidada.
/// </summary>
public sealed class SpecApproval
{
    private SpecApproval()
    {
    }

    public Guid Id { get; private set; }

    public Guid SpecificationId { get; private set; }

    public int RevisionNumber { get; private set; }

    public string ContentHash { get; private set; } = string.Empty;

    public PlatformRole Role { get; private set; }

    public ApprovalDecision Decision { get; private set; }

    public string UserId { get; private set; } = string.Empty;

    public string UserName { get; private set; } = string.Empty;

    public string Comment { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? InvalidatedAt { get; private set; }

    public string? InvalidationReason { get; private set; }

    public bool IsValidFor(SpecRevision revision) =>
        Decision == ApprovalDecision.Approved && InvalidatedAt is null
        && string.Equals(ContentHash, revision.ContentHash, StringComparison.Ordinal);

    internal static SpecApproval Create(
        Guid specificationId, SpecRevision revision, PlatformRole role, ApprovalDecision decision, SpecActor actor, string comment) => new()
    {
        Id = Guid.CreateVersion7(),
        SpecificationId = specificationId,
        RevisionNumber = revision.Number,
        ContentHash = revision.ContentHash,
        Role = role,
        Decision = decision,
        UserId = actor.Id,
        UserName = actor.Name,
        Comment = comment.Trim(),
        CreatedAt = DateTimeOffset.UtcNow,
    };

    internal void Invalidate(string reason)
    {
        InvalidatedAt ??= DateTimeOffset.UtcNow;
        InvalidationReason ??= reason;
    }
}
