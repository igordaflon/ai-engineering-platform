using AIEngineeringPlatform.Core.Specifications;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AIEngineeringPlatform.Infrastructure.Persistence;

internal sealed class SpecificationRepository(PlatformDbContext dbContext) : ISpecificationRepository
{
    private static readonly SpecificationStatus[] AgentStatuses =
        [SpecificationStatus.Drafting, SpecificationStatus.Clarifying, SpecificationStatus.QualityReview];

    public async Task AddAsync(Specification specification, CancellationToken cancellationToken = default)
    {
        dbContext.Specifications.Add(specification);
        await SaveChangesAsync(cancellationToken);
    }

    public Task<Specification?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        WithChildren().FirstOrDefaultAsync(specification => specification.Id == id, cancellationToken);

    public Task<Specification?> FindActiveByWorkItemAsync(string workItemKey, CancellationToken cancellationToken = default) =>
        WithChildren()
            .Where(specification => specification.WorkItemKey == workItemKey
                && specification.Status != SpecificationStatus.Discarded
                && specification.Status != SpecificationStatus.InDevelopment)
            .OrderByDescending(specification => specification.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListAwaitingAgentAsync(int limit, CancellationToken cancellationToken = default) =>
        await dbContext.Specifications
            .Where(specification => AgentStatuses.Contains(specification.Status))
            .OrderBy(specification => specification.UpdatedAt)
            .Take(limit)
            .Select(specification => specification.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListPendingDevelopmentAsync(int limit, CancellationToken cancellationToken = default) =>
        await dbContext.Specifications
            .Where(specification => specification.Status == SpecificationStatus.InDevelopment && specification.ExecutionId == null)
            .OrderBy(specification => specification.StartedAt)
            .Take(limit)
            .Select(specification => specification.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SpecificationSummary>> ListAsync(
        int limit, IReadOnlyCollection<SpecificationStatus>? statuses = null, CancellationToken cancellationToken = default)
    {
        var query = dbContext.Specifications.AsNoTracking();
        if (statuses is { Count: > 0 })
        {
            query = query.Where(specification => statuses.Contains(specification.Status));
        }

        var rows = await query
            .OrderByDescending(specification => specification.UpdatedAt)
            .Take(limit)
            .Select(specification => new
            {
                specification.Id,
                specification.WorkItemKey,
                specification.WorkItemUrl,
                specification.SourceTitle,
                specification.Repository,
                specification.Status,
                specification.Criticality,
                specification.ExecutionId,
                specification.CreatedAt,
                specification.UpdatedAt,
                Current = specification.Revisions
                    .OrderByDescending(revision => revision.Number)
                    .Select(revision => new { revision.Number, revision.ContentHash })
                    .FirstOrDefault(),
                OpenQuestions = specification.Questions.Count(question => question.Answer == null),
                Approvals = specification.Approvals
                    .Where(approval => approval.Decision == ApprovalDecision.Approved && approval.InvalidatedAt == null)
                    .Select(approval => new { approval.Role, approval.ContentHash })
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(row => new SpecificationSummary(
                row.Id,
                row.WorkItemKey,
                row.WorkItemUrl,
                row.SourceTitle,
                row.Repository,
                row.Status,
                row.Criticality,
                row.Current?.Number ?? 0,
                row.OpenQuestions,
                row.Approvals.Where(approval => approval.ContentHash == row.Current?.ContentHash).Select(approval => approval.Role).ToList(),
                row.ExecutionId,
                row.CreatedAt,
                row.UpdatedAt))
            .ToList();
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new SpecificationConcurrencyException(exception);
        }
        catch (DbUpdateException exception) when (IsAuditSequenceConflict(exception))
        {
            // O EF insere os eventos de auditoria antes de atualizar a spec. Quando outra pessoa gravou antes,
            // a sequência do evento já existe: é o mesmo conflito, detectado um passo antes do token.
            throw new SpecificationConcurrencyException(exception);
        }
    }

    private static bool IsAuditSequenceConflict(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteErrorCode: 19 } sqlite
        && sqlite.Message.Contains("SpecAuditEvents.SpecificationId, SpecAuditEvents.Sequence", StringComparison.Ordinal);

    private IQueryable<Specification> WithChildren() =>
        dbContext.Specifications
            .Include(specification => specification.Revisions)
            .Include(specification => specification.Questions)
            .Include(specification => specification.QualityReports)
            .Include(specification => specification.Approvals)
            .Include(specification => specification.AuditEvents)
            .AsSplitQuery();
}
