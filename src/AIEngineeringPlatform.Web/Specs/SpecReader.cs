using AIEngineeringPlatform.Agents.Specs;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.Specifications;

namespace AIEngineeringPlatform.Web.Specs;

/// <summary>A spec como a página mostra, lida num escopo próprio. As entidades ficam só para leitura.</summary>
/// <param name="Execution">A execução de desenvolvimento atual, se houver.</param>
/// <param name="CanRetryDevelopment">A execução atual não entregou PR e não está rodando.</param>
public sealed record SpecDetail(
    Specification Specification,
    Execution? Execution,
    bool CanRetryDevelopment,
    IReadOnlyList<PlatformRole> RequiredRoles,
    IReadOnlyList<PlatformRole> MissingRoles);

internal sealed class SpecReader(IServiceScopeFactory scopes, ApprovalPolicy policy)
{
    public ApprovalPolicy Policy => policy;

    public async Task<IReadOnlyList<SpecificationSummary>> ListAsync(
        IReadOnlyCollection<SpecificationStatus>? statuses, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISpecificationRepository>().ListAsync(200, statuses, cancellationToken);
    }

    public async Task<SpecDetail?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var specification = await scope.ServiceProvider.GetRequiredService<ISpecificationRepository>().FindAsync(id, cancellationToken);
        if (specification is null)
        {
            return null;
        }

        var execution = specification.ExecutionId is { } executionId
            ? await scope.ServiceProvider.GetRequiredService<IExecutionRepository>().FindAsync(executionId, cancellationToken)
            : null;
        var canRetry = specification.Status == SpecificationStatus.InDevelopment
            && specification.ExecutionId is not null
            && scope.ServiceProvider.GetRequiredService<SpecDevelopmentService>().CanRetry(execution);

        return new SpecDetail(
            specification,
            execution,
            canRetry,
            specification.Criticality is { } criticality ? policy.RequiredRoles(criticality) : [],
            specification.MissingApprovals(policy));
    }
}
