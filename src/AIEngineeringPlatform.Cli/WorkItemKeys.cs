using System.Text.RegularExpressions;

namespace AIEngineeringPlatform.Cli;

/// <summary>Chave de card do Jira, informada direto (KAN-12) ou dentro do link do card.</summary>
internal static partial class WorkItemKeys
{
    /// <returns>A chave em maiúsculas, ou nulo quando o texto não traz uma.</returns>
    public static string? Normalize(string value)
    {
        var match = Key().Match(value.Trim());
        return match.Success ? match.Value.ToUpperInvariant() : null;
    }

    // Aceita "KAN-12", ".../browse/KAN-12" e "...?selectedIssue=KAN-12".
    [GeneratedRegex(@"(?<![A-Za-z0-9])[A-Za-z][A-Za-z0-9_]+-\d+(?![A-Za-z0-9])")]
    private static partial Regex Key();
}
