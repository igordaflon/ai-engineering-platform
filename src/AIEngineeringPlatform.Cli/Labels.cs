using System.Globalization;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Workspaces;

namespace AIEngineeringPlatform.Cli;

/// <summary>Textos e cores de apresentação.</summary>
internal static class Labels
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    /// <param name="stepId">Id da etapa gravado no histórico (ver StepIds).</param>
    public static string Agent(string stepId) => stepId switch
    {
        AgentIds.Requirements => "Requirements Agent",
        AgentIds.Architecture => "Architecture Agent",
        AgentIds.Developer => "Developer Agent",
        AgentIds.QA => "QA Agent",
        AgentIds.CodeReviewer => "Code Reviewer Agent",
        StepIds.Verification => "Verificação (build e testes)",
        StepIds.Correction => "Developer Agent: correção",
        StepIds.FinalVerification => "Verificação final (build e testes)",
        StepIds.FinalReview => "Code Reviewer Agent: revisão final",
        StepIds.Publication => "Publicação (pull request e card)",
        _ => stepId,
    };

    public static string FileChange(FileChangeKind kind) => kind switch
    {
        FileChangeKind.Added => "novo",
        FileChangeKind.Modified => "alterado",
        FileChangeKind.Deleted => "removido",
        FileChangeKind.Renamed => "renomeado",
        _ => kind.ToString(),
    };

    public static (string Text, string Color) Status(ExecutionStatus status) => status switch
    {
        ExecutionStatus.Pending => ("Pendente", "grey"),
        ExecutionStatus.Running => ("Em execução", "blue"),
        ExecutionStatus.Completed => ("Concluída", "green"),
        ExecutionStatus.Failed => ("Falhou", "red"),
        ExecutionStatus.Cancelled => ("Cancelada", "yellow"),
        _ => (status.ToString(), "grey"),
    };

    public static string Scenario(ScenarioType type) => type switch
    {
        ScenarioType.Positive => "Positivo",
        ScenarioType.Negative => "Negativo",
        ScenarioType.EdgeCase => "Borda",
        _ => type.ToString(),
    };

    public static (string Text, string Color) Severity(FindingSeverity severity) => severity switch
    {
        FindingSeverity.Low => ("Baixa", "grey"),
        FindingSeverity.Medium => ("Média", "yellow"),
        FindingSeverity.High => ("Alta", "red"),
        FindingSeverity.Critical => ("Crítica", "red bold"),
        _ => (severity.ToString(), "grey"),
    };

    public static (string Text, string Color) Verdict(ReviewVerdict verdict) => verdict switch
    {
        ReviewVerdict.Approved => ("Aprovada", "green"),
        ReviewVerdict.ApprovedWithRemarks => ("Aprovada com ressalvas", "yellow"),
        ReviewVerdict.ChangesRequired => ("Requer ajustes", "red"),
        _ => (verdict.ToString(), "grey"),
    };

    /// <summary>Primeira linha de um texto: a demanda vinda de um card traz a descrição inteira.</summary>
    public static string FirstLine(string text)
    {
        var line = text.ReplaceLineEndings("\n").Split('\n', 2)[0].Trim();
        return line.Length < text.Trim().Length ? line + " (...)" : line;
    }

    public static string Date(DateTimeOffset? value) =>
        value?.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", Culture) ?? "—";

    public static string Duration(TimeSpan? value) =>
        value is { } duration ? string.Create(Culture, $"{duration.TotalSeconds:0.00} s") : "—";

    public static string Usage(TokenUsage usage)
    {
        if (!usage.IsAvailable)
        {
            return "indisponível";
        }

        var cache = usage.CacheReadTokens is > 0 || usage.CacheWriteTokens is > 0
            ? $" (cache: {Number(usage.CacheReadTokens)} lidos, {Number(usage.CacheWriteTokens)} gravados)"
            : string.Empty;
        var cost = usage.EstimatedCost is { } value ? string.Create(Culture, $" · custo estimado US$ {value:0.0000}") : string.Empty;
        return $"entrada {Number(usage.InputTokens)}{cache}, saída {Number(usage.OutputTokens)}, total {Number(usage.TotalTokens)} tokens{cost}";
    }

    private static string Number(long? value) => value?.ToString("N0", Culture) ?? "—";
}
