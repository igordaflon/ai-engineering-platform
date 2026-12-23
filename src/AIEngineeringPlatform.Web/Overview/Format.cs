using System.Globalization;
using AIEngineeringPlatform.Agents.Automation;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;

namespace AIEngineeringPlatform.Web.Overview;

/// <summary>Um selo colorido: o texto e a classe CSS da cor.</summary>
public readonly record struct BadgeInfo(string Text, string CssClass);

/// <summary>
/// Formatação em pt-BR para o painel. As datas saem no fuso do servidor, que é o da squad: o painel roda
/// numa máquina da própria equipe.
/// </summary>
internal static class Format
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    public static string Number(long value) => value.ToString("N0", Culture);

    public static string Percent(double? value) => value is { } rate ? rate.ToString("P0", Culture) : "—";

    public static string Money(decimal? value)
    {
        if (value is not { } amount)
        {
            return "—";
        }

        var digits = amount >= 1 ? 2 : amount >= 0.01m ? 3 : 4;
        return "US$ " + amount.ToString("N" + digits, Culture);
    }

    public static string Duration(double? seconds)
    {
        if (seconds is not { } value)
        {
            return "—";
        }

        var total = (long)Math.Round(value);
        if (total < 60)
        {
            return $"{total} s";
        }

        var minutes = total / 60;
        return minutes < 60 ? $"{minutes} min {total % 60} s" : $"{minutes / 60} h {minutes % 60} min";
    }

    public static string Ago(DateTimeOffset? at, DateTimeOffset now)
    {
        if (at is not { } moment)
        {
            return "nunca";
        }

        var seconds = Math.Max(0, (now - moment).TotalSeconds);
        return seconds switch
        {
            < 60 => $"há {Math.Round(seconds)} s",
            < 3600 => $"há {Math.Round(seconds / 60)} min",
            _ => $"há {Math.Round(seconds / 3600)} h",
        };
    }

    public static string Time(DateTimeOffset at) => at.ToLocalTime().ToString("HH:mm:ss", Culture);

    public static string DateTime(DateTimeOffset at) => at.ToLocalTime().ToString("dd/MM HH:mm", Culture);

    public static string Day(DateOnly day) => day.ToString("dd/MM", Culture);

    public static BadgeInfo Status(ExecutionStatus status) => status switch
    {
        ExecutionStatus.Completed => new("Concluída", "b-good"),
        ExecutionStatus.Failed => new("Falhou", "b-crit"),
        ExecutionStatus.Cancelled => new("Cancelada", "b-warn"),
        ExecutionStatus.Running => new("Em execução", "b-run"),
        _ => new("Pendente", "b-mut"),
    };

    public static BadgeInfo Verdict(ReviewVerdict verdict) => verdict switch
    {
        ReviewVerdict.Approved => new("Aprovada", "b-good"),
        ReviewVerdict.ApprovedWithRemarks => new("Aprovada com ressalvas", "b-warn"),
        _ => new("Requer ajustes", "b-crit"),
    };

    public static BadgeInfo Severity(string severity) => Enum.TryParse<FindingSeverity>(severity, ignoreCase: true, out var value)
        ? value switch
        {
            FindingSeverity.Critical => new("Crítica", "b-crit"),
            FindingSeverity.High => new("Alta", "b-crit"),
            FindingSeverity.Medium => new("Média", "b-warn"),
            _ => new("Baixa", "b-mut"),
        }
        : new(severity, "b-mut");

    public static BadgeInfo Event(AutomationEventKind kind) => kind switch
    {
        AutomationEventKind.Success => new("Sucesso", "b-good"),
        AutomationEventKind.Failure => new("Falha", "b-crit"),
        _ => new("Informação", "b-mut"),
    };

    /// <summary>O número do pull request, a partir do fim da URL.</summary>
    public static string PullRequest(string url, bool? isDraft) =>
        "#" + url.TrimEnd('/').Split('/')[^1] + (isDraft == true ? " (rascunho)" : "");
}
