using AIEngineeringPlatform.Core.Executions;
using Microsoft.EntityFrameworkCore;

namespace AIEngineeringPlatform.Infrastructure.Persistence;

internal sealed class ExecutionRepository(PlatformDbContext dbContext) : IExecutionRepository
{
    public async Task AddAsync(Execution execution, CancellationToken cancellationToken = default)
    {
        dbContext.Executions.Add(execution);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public Task<Execution?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.Executions
            .AsNoTracking()
            .Include(execution => execution.AgentExecutions.OrderBy(agent => agent.Sequence))
            .FirstOrDefaultAsync(execution => execution.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ExecutionSummary>> ListRecentAsync(
        int limit, CancellationToken cancellationToken = default) =>
        await dbContext.Executions
            .OrderByDescending(execution => execution.CreatedAt)
            .Take(limit)
            .Select(execution => new ExecutionSummary(
                execution.Id,
                execution.WorkflowName,
                execution.OriginalRequest,
                execution.Status,
                execution.CreatedAt,
                execution.AgentExecutions.Count(agent => agent.Status == ExecutionStatus.Completed),
                execution.AgentExecutions.Count,
                execution.AgentExecutions.Any(agent => agent.IsSimulated),
                execution.WorkItemKey))
            .ToListAsync(cancellationToken);
}
