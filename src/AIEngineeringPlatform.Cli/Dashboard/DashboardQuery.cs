using System.Text.Json;
using AIEngineeringPlatform.Agents.Automation;
using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AIEngineeringPlatform.Cli.Dashboard;

/// <summary>
/// Monta o que o painel mostra a partir do banco e do estado da automação. Todo número vem de uma execução
/// registrada: nada é estimado além do custo, que já é uma estimativa pela tabela de preços.
/// </summary>
internal sealed class DashboardQuery(
    IExecutionRepository repository, SquadAutomationStatus automation, IServiceProvider services, IConfiguration configuration)
{
    /// <summary>Quantas execuções o painel lê. Cobre meses de uso de uma squad com folga.</summary>
    private const int ExecutionLimit = 2000;

    private const int RecentLimit = 50;

    /// <summary>Uma execução sem nenhuma atividade há mais tempo que isso provavelmente teve o processo encerrado.</summary>
    private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(2);

    /// <param name="days">Período, em dias até hoje. Zero é todo o histórico.</param>
    /// <param name="includeSimulated">Inclui execuções do DemoProvider nas métricas e no histórico.</param>
    public async Task<DashboardOverview> GetOverviewAsync(int days, bool includeSimulated, CancellationToken cancellationToken)
    {
        var executions = await repository.ListOverviewAsync(ExecutionLimit, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var since = days == 0 ? (DateTimeOffset?)null : new DateTimeOffset(DateTime.Today.AddDays(-(days - 1)));

        var inPeriod = executions.Where(execution => since is null || execution.CreatedAt >= since).ToList();
        var visible = inPeriod.Where(execution => includeSimulated || !execution.IsSimulated).ToList();
        var finished = visible.Where(execution => execution.Status is not (ExecutionStatus.Running or ExecutionStatus.Pending)).ToList();

        return new DashboardOverview(
            now,
            Providers(),
            automation.Snapshot(),
            new DashboardFilter(days, includeSimulated, inPeriod.Count - visible.Count, since),
            Kpis(finished),
            Daily(finished, since, days),
            CostByAgent(finished),
            executions.Where(execution => execution.Status == ExecutionStatus.Running).Select(execution => View(execution, now)).ToList(),
            finished.Take(RecentLimit).Select(execution => View(execution, now)).ToList());
    }

    public async Task<ExecutionView?> GetExecutionAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await repository.FindAsync(id, cancellationToken) is not { } execution)
        {
            return null;
        }

        var overview = new ExecutionOverview(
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
            execution.AgentExecutions.Select(step => new StepOverview(
                step.Sequence,
                step.AgentId,
                step.Provider,
                step.Model,
                step.IsSimulated,
                step.Status,
                step.ErrorMessage,
                step.StartedAt,
                step.CompletedAt,
                step.Usage,
                IsReview(step.AgentId) ? step.Output : null)).ToList());

        return View(overview, DateTimeOffset.UtcNow) with { Review = Review(overview) };
    }

    private List<ProviderView> Providers() => AgentIds.All
        .Select(agentId => (agentId, info: services.GetRequiredKeyedService<AgentProviderInfo>(agentId)))
        .Select(pair => new ProviderView(pair.agentId, StepLabel(pair.agentId), pair.info.Provider, pair.info.Model, pair.info.IsSimulated))
        .ToList();

    private static DashboardKpis Kpis(List<ExecutionOverview> finished)
    {
        var completed = finished.Count(execution => execution.Status == ExecutionStatus.Completed);
        var failed = finished.Count(execution => execution.Status == ExecutionStatus.Failed);
        var pullRequests = finished.Where(execution => execution.PullRequestUrl is not null).ToList();

        var firstReviews = finished
            .Select(execution => Verdict(execution, AgentIds.CodeReviewer))
            .OfType<ReviewVerdict>()
            .ToList();

        // Custo só entra quando a execução informou consumo e todas as etapas com consumo têm preço.
        var real = finished.Where(execution => !execution.IsSimulated).ToList();
        var costed = real.Where(execution => execution.TotalUsage.EstimatedCost is not null).ToList();
        var totalCost = costed.Count == 0 ? (decimal?)null : costed.Sum(execution => execution.TotalUsage.EstimatedCost!.Value);
        var allCosted = real.Count > 0 && costed.Count == real.Count;

        var durations = finished
            .Where(execution => execution.Status == ExecutionStatus.Completed && execution.StartedAt is not null && execution.CompletedAt is not null)
            .Select(execution => (execution.CompletedAt!.Value - execution.StartedAt!.Value).TotalSeconds)
            .ToList();

        return new DashboardKpis(
            Finished: finished.Count,
            Completed: completed,
            Failed: failed,
            Cancelled: finished.Count(execution => execution.Status == ExecutionStatus.Cancelled),
            PullRequests: pullRequests.Count,
            DraftPullRequests: pullRequests.Count(execution => execution.PullRequestIsDraft == true),
            SuccessRate: completed + failed == 0 ? null : (double)completed / (completed + failed),
            FirstReviews: firstReviews.Count,
            FirstReviewApproved: firstReviews.Count(verdict => verdict != ReviewVerdict.ChangesRequired),
            FirstReviewApprovalRate: firstReviews.Count == 0
                ? null
                : (double)firstReviews.Count(verdict => verdict != ReviewVerdict.ChangesRequired) / firstReviews.Count,
            CorrectionRounds: finished.Count(execution => execution.Steps.Any(step => step.StepId == StepIds.Correction)),
            TotalCost: totalCost,
            CostedExecutions: costed.Count,
            RealExecutions: real.Count,
            // Inclui o custo das execuções que falharam: é o que cada PR custou de fato.
            CostPerPullRequest: allCosted && pullRequests.Count > 0 ? totalCost / pullRequests.Count : null,
            MedianDurationSeconds: Median(durations));
    }

    private static List<DailyOutcome> Daily(List<ExecutionOverview> finished, DateTimeOffset? since, int days)
    {
        if (finished.Count == 0)
        {
            return [];
        }

        // Todo o histórico vai em até 90 dias para trás, a partir da execução mais antiga.
        var first = since?.Date ?? finished.Min(execution => execution.CreatedAt.LocalDateTime.Date);
        var start = days == 0 && (DateTime.Today - first).TotalDays > 89 ? DateTime.Today.AddDays(-89) : first;
        var byDay = finished.ToLookup(execution => execution.CreatedAt.LocalDateTime.Date);

        var result = new List<DailyOutcome>();
        for (var day = start; day <= DateTime.Today; day = day.AddDays(1))
        {
            var items = byDay[day].ToList();
            result.Add(new DailyOutcome(
                DateOnly.FromDateTime(day),
                items.Count(execution => execution.Status == ExecutionStatus.Completed),
                items.Count(execution => execution.Status == ExecutionStatus.Cancelled),
                items.Count(execution => execution.Status == ExecutionStatus.Failed)));
        }

        return result;
    }

    private static List<AgentCost> CostByAgent(List<ExecutionOverview> finished) => finished
        .Where(execution => !execution.IsSimulated)
        .SelectMany(execution => execution.Steps)
        .Where(step => step.Usage.IsAvailable)
        .GroupBy(step => StepIds.BaseId(step.StepId))
        .Select(group => new AgentCost(
            group.Key,
            StepLabel(group.Key),
            group.All(step => step.Usage.EstimatedCost is not null) ? group.Sum(step => step.Usage.EstimatedCost!.Value) : null,
            group.Sum(step => step.Usage.TotalTokens ?? 0)))
        .OrderBy(cost => AgentIds.All.ToList().IndexOf(cost.Agent))
        .ToList();

    private ExecutionView View(ExecutionOverview execution, DateTimeOffset now)
    {
        var lastActivity = execution.Steps
            .Select(step => step.CompletedAt ?? step.StartedAt)
            .Append(execution.StartedAt ?? execution.CreatedAt)
            .Max();
        var executed = execution.Steps.Select(step => step.StepId).ToHashSet();
        var planned = execution.Status == ExecutionStatus.Running
            ? PlannedSteps(execution).Where(stepId => !executed.Contains(stepId)).Select(StepLabel).ToList()
            : [];
        var usage = execution.TotalUsage;

        return new ExecutionView(
            execution.Id,
            Title(execution),
            execution.WorkItemKey,
            WorkItemUrl(execution.WorkItemKey),
            execution.Status,
            execution.ErrorMessage,
            execution.CreatedAt,
            execution.StartedAt,
            execution.CompletedAt,
            Seconds(execution.StartedAt, execution.CompletedAt ?? (execution.Status == ExecutionStatus.Running ? now : null)),
            execution.PullRequestUrl,
            execution.PullRequestIsDraft,
            execution.IsSimulated,
            usage.EstimatedCost,
            usage.TotalTokens,
            Verdict(execution, AgentIds.CodeReviewer),
            Verdict(execution, StepIds.FinalReview) ?? Verdict(execution, AgentIds.CodeReviewer),
            lastActivity,
            execution.Status == ExecutionStatus.Running && now - lastActivity > StaleAfter,
            execution.Steps.Select(step => new StepView(
                step.StepId,
                StepLabel(step.StepId),
                step.Status,
                step.Provider,
                step.Model,
                step.IsSimulated,
                step.StartedAt,
                step.CompletedAt,
                Seconds(step.StartedAt, step.CompletedAt ?? (step.Status == ExecutionStatus.Running ? now : null)),
                step.Usage.EstimatedCost,
                step.Usage.TotalTokens,
                step.ErrorMessage)).ToList(),
            planned,
            Review: null);
    }

    /// <summary>As etapas previstas para uma execução em andamento. A rodada de correção só aparece se acontecer.</summary>
    private static IEnumerable<string> PlannedSteps(ExecutionOverview execution)
    {
        yield return AgentIds.Requirements;
        yield return AgentIds.Architecture;
        yield return AgentIds.Developer;
        yield return AgentIds.QA;
        if (execution.Repository is not null)
        {
            yield return StepIds.Verification;
        }

        yield return AgentIds.CodeReviewer;
        if (execution.WorkItemKey is not null)
        {
            yield return StepIds.Publication;
        }
    }

    private static ReviewVerdict? Verdict(ExecutionOverview execution, string stepId) =>
        ReadReview(execution.Steps.FirstOrDefault(step => step.StepId == stepId && step.Status == ExecutionStatus.Completed)?.ReviewOutput)?.Verdict;

    private static ReviewView? Review(ExecutionOverview execution)
    {
        var step = execution.Steps.LastOrDefault(step => IsReview(step.StepId) && step.Status == ExecutionStatus.Completed);
        return ReadReview(step?.ReviewOutput);
    }

    /// <summary>Lê o parecer sem exigir o contrato inteiro: uma revisão antiga ou parcial ainda mostra o que tem.</summary>
    private static ReviewView? ReadReview(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(output);
            var root = document.RootElement;
            if (!root.TryGetProperty("verdict", out var verdictValue)
                || !Enum.TryParse<ReviewVerdict>(verdictValue.GetString(), ignoreCase: true, out var verdict))
            {
                return null;
            }

            var findings = root.TryGetProperty("findings", out var findingsValue) && findingsValue.ValueKind == JsonValueKind.Array
                ? findingsValue.EnumerateArray().Select(finding => new FindingView(
                    Text(finding, "id"), Text(finding, "severity"), Text(finding, "category"), Text(finding, "description"))).ToList()
                : [];
            return new ReviewView(verdict, Text(root, "summary"), findings);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private static bool IsReview(string stepId) => stepId is AgentIds.CodeReviewer or StepIds.FinalReview;

    /// <summary>A primeira linha da demanda. Num card, é "KAN-12: título".</summary>
    private static string Title(ExecutionOverview execution)
    {
        var line = execution.OriginalRequest.ReplaceLineEndings("\n").Split('\n', 2)[0].Trim();
        return execution.WorkItemKey is { } key && line.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase)
            ? line[(key.Length + 1)..].Trim()
            : line;
    }

    private string? WorkItemUrl(string? key) =>
        key is not null && configuration["Jira:BaseUrl"] is { Length: > 0 } baseUrl ? $"{baseUrl.TrimEnd('/')}/browse/{key}" : null;

    private static double? Seconds(DateTimeOffset? start, DateTimeOffset? end) =>
        start is { } from && end is { } to ? Math.Max(0, (to - from).TotalSeconds) : null;

    private static double? Median(List<double> values)
    {
        if (values.Count == 0)
        {
            return null;
        }

        values.Sort();
        var middle = values.Count / 2;
        return values.Count % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
    }

    private static string StepLabel(string stepId) => stepId switch
    {
        AgentIds.Requirements => "Requisitos",
        AgentIds.Architecture => "Arquitetura",
        AgentIds.Developer => "Desenvolvimento",
        AgentIds.QA => "Testes (QA)",
        AgentIds.CodeReviewer => "Revisão de código",
        StepIds.Verification => "Build e testes",
        StepIds.Correction => "Correção",
        StepIds.FinalVerification => "Build e testes finais",
        StepIds.FinalReview => "Revisão final",
        StepIds.Publication => "Pull request",
        _ => stepId,
    };
}

internal sealed record DashboardOverview(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<ProviderView> Providers,
    AutomationSnapshot Automation,
    DashboardFilter Filter,
    DashboardKpis Kpis,
    IReadOnlyList<DailyOutcome> Daily,
    IReadOnlyList<AgentCost> CostByAgent,
    IReadOnlyList<ExecutionView> Running,
    IReadOnlyList<ExecutionView> Recent);

internal sealed record ProviderView(string Agent, string Label, string Provider, string Model, bool IsSimulated);

/// <param name="HiddenSimulated">Execuções simuladas do período que ficaram de fora.</param>
internal sealed record DashboardFilter(int Days, bool IncludeSimulated, int HiddenSimulated, DateTimeOffset? Since);

/// <param name="SuccessRate">Concluídas sobre concluídas e com falha. Canceladas ficam de fora.</param>
/// <param name="FirstReviewApprovalRate">Aprovadas, com ou sem ressalvas, na primeira revisão.</param>
/// <param name="CostPerPullRequest">Custo de todas as execuções reais do período, inclusive as com falha, por PR aberto.</param>
internal sealed record DashboardKpis(
    int Finished,
    int Completed,
    int Failed,
    int Cancelled,
    int PullRequests,
    int DraftPullRequests,
    double? SuccessRate,
    int FirstReviews,
    int FirstReviewApproved,
    double? FirstReviewApprovalRate,
    int CorrectionRounds,
    decimal? TotalCost,
    int CostedExecutions,
    int RealExecutions,
    decimal? CostPerPullRequest,
    double? MedianDurationSeconds);

internal sealed record DailyOutcome(DateOnly Date, int Completed, int Cancelled, int Failed);

internal sealed record AgentCost(string Agent, string Label, decimal? Cost, long Tokens);

/// <param name="IsStale">Em andamento, mas sem atividade há horas: o processo provavelmente foi encerrado.</param>
/// <param name="PlannedSteps">Etapas previstas que ainda não começaram, só nas execuções em andamento.</param>
internal sealed record ExecutionView(
    Guid Id,
    string Title,
    string? WorkItemKey,
    string? WorkItemUrl,
    ExecutionStatus Status,
    string? ErrorMessage,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    double? DurationSeconds,
    string? PullRequestUrl,
    bool? PullRequestIsDraft,
    bool IsSimulated,
    decimal? Cost,
    long? Tokens,
    ReviewVerdict? FirstVerdict,
    ReviewVerdict? FinalVerdict,
    DateTimeOffset LastActivityAt,
    bool IsStale,
    IReadOnlyList<StepView> Steps,
    IReadOnlyList<string> PlannedSteps,
    ReviewView? Review);

internal sealed record StepView(
    string Id,
    string Label,
    ExecutionStatus Status,
    string Provider,
    string Model,
    bool IsSimulated,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    double? DurationSeconds,
    decimal? Cost,
    long? Tokens,
    string? ErrorMessage);

internal sealed record ReviewView(ReviewVerdict Verdict, string Summary, IReadOnlyList<FindingView> Findings);

internal sealed record FindingView(string Id, string Severity, string Category, string Description);
