namespace AIEngineeringPlatform.Web.Overview;

/// <summary>
/// Lê a visão geral num escopo novo a cada consulta. Um componente interativo vive enquanto a aba está aberta,
/// e um DbContext do escopo do circuito acumularia entidades e conflitos ao longo de horas.
/// </summary>
internal sealed class OverviewReader(IServiceScopeFactory scopes)
{
    public async Task<DashboardOverview> GetOverviewAsync(int days, bool includeSimulated, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DashboardQuery>().GetOverviewAsync(days, includeSimulated, cancellationToken);
    }

    public async Task<ExecutionView?> GetExecutionAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DashboardQuery>().GetExecutionAsync(id, cancellationToken);
    }
}
