using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;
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

    public async Task<IReadOnlyList<ExecutionOverview>> ListOverviewAsync(
        int limit, CancellationToken cancellationToken = default)
    {
        var rows = await dbContext.Executions
            .AsNoTracking()
            .OrderByDescending(execution => execution.CreatedAt)
            .Take(limit)
            .Select(execution => new
            {
                execution.Id,
                execution.OriginalRequest,
                execution.Status,
                execution.ErrorMessage,
                execution.CreatedAt,
                execution.StartedAt,
                execution.CompletedAt,
                execution.Repository,
                execution.CommitSha,
                execution.WorkItemKey,
                execution.PullRequestUrl,
                execution.PullRequestIsDraft,
                Steps = execution.AgentExecutions
                    .OrderBy(agent => agent.Sequence)
                    .Select(agent => new
                    {
                        agent.Sequence,
                        agent.AgentId,
                        agent.Provider,
                        agent.Model,
                        agent.IsSimulated,
                        agent.Status,
                        agent.ErrorMessage,
                        agent.StartedAt,
                        agent.CompletedAt,
                        agent.Usage.InputTokens,
                        agent.Usage.OutputTokens,
                        agent.Usage.TotalTokens,
                        agent.Usage.CacheReadTokens,
                        agent.Usage.CacheWriteTokens,
                        agent.Usage.EstimatedCost,
                        ReviewOutput = agent.AgentId == AgentIds.CodeReviewer || agent.AgentId == StepIds.FinalReview
                            ? agent.Output
                            : null,
                    })
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(row => new ExecutionOverview(
                row.Id,
                row.OriginalRequest,
                row.Status,
                row.ErrorMessage,
                row.CreatedAt,
                row.StartedAt,
                row.CompletedAt,
                row.Repository,
                row.CommitSha,
                row.WorkItemKey,
                row.PullRequestUrl,
                row.PullRequestIsDraft,
                row.Steps.Select(step => new StepOverview(
                    step.Sequence,
                    step.AgentId,
                    step.Provider,
                    step.Model,
                    step.IsSimulated,
                    step.Status,
                    step.ErrorMessage,
                    step.StartedAt,
                    step.CompletedAt,
                    new TokenUsage
                    {
                        InputTokens = step.InputTokens,
                        OutputTokens = step.OutputTokens,
                        TotalTokens = step.TotalTokens,
                        CacheReadTokens = step.CacheReadTokens,
                        CacheWriteTokens = step.CacheWriteTokens,
                        EstimatedCost = step.EstimatedCost,
                    },
                    step.ReviewOutput)).ToList()))
            .ToList();
    }
}
