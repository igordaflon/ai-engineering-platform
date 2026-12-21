using System.Globalization;
using AIEngineeringPlatform.Core.Executions;

namespace AIEngineeringPlatform.Agents.Workflows;

/// <summary>Resumo do consumo de uma execução, em texto, para o comentário do card.</summary>
internal static class UsageReport
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    public static IReadOnlyList<string> Lines(Execution execution)
    {
        var steps = execution.AgentExecutions.Where(agent => agent.Usage.IsAvailable).ToList();
        if (steps.Count == 0)
        {
            return ["Consumo indisponível: o provedor não informou tokens."];
        }

        var total = execution.TotalUsage;
        var models = string.Join(", ", steps.Select(agent => agent.Model).Distinct());
        var lines = new List<string>
        {
            $"Custo estimado: {Cost(total.EstimatedCost)}",
            $"Tokens: {Tokens(total)}",
            $"Modelo: {models}",
        };

        if (execution.StartedAt is { } startedAt)
        {
            lines.Add($"Duração: {Duration(DateTimeOffset.UtcNow - startedAt)}");
        }

        lines.AddRange(steps.Select(agent =>
            $"{agent.AgentId}: {Number(agent.Usage.TotalTokens)} tokens · {Cost(agent.Usage.EstimatedCost)}"));
        lines.Add($"Execução {execution.Id}. O custo é uma estimativa pela tabela de preços configurada na plataforma; o valor cobrado está no Claude Console.");
        return lines;
    }

    private static string Tokens(TokenUsage usage)
    {
        var cache = usage.CacheReadTokens is > 0 || usage.CacheWriteTokens is > 0
            ? $" ({Number(usage.CacheReadTokens)} lidos do cache, {Number(usage.CacheWriteTokens)} gravados)"
            : string.Empty;
        return $"{Number(usage.InputTokens)} de entrada{cache} e {Number(usage.OutputTokens)} de saída";
    }

    private static string Cost(decimal? value) => value is { } cost
        ? string.Create(Culture, $"US$ {cost:0.0000}")
        : "sem preço configurado";

    private static string Duration(TimeSpan value) =>
        value.TotalMinutes >= 1 ? $"{(int)value.TotalMinutes} min {value.Seconds} s" : $"{value.Seconds} s";

    private static string Number(long? value) => value?.ToString("N0", Culture) ?? "—";
}
