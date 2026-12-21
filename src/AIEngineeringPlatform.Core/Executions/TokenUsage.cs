namespace AIEngineeringPlatform.Core.Executions;

/// <summary>Consumo informado pelo provedor. Nulo significa "não informado", o que é diferente de zero.</summary>
public sealed record TokenUsage
{
    /// <summary>Todos os tokens de entrada, inclusive os lidos e gravados no cache.</summary>
    public long? InputTokens { get; init; }

    public long? OutputTokens { get; init; }

    public long? TotalTokens { get; init; }

    /// <summary>Parte de <see cref="InputTokens"/> lida do prompt cache.</summary>
    public long? CacheReadTokens { get; init; }

    /// <summary>Parte de <see cref="InputTokens"/> gravada no prompt cache.</summary>
    public long? CacheWriteTokens { get; init; }

    /// <summary>Custo estimado em dólares, pela tabela de preços configurada. Nulo quando o modelo não tem preço.</summary>
    public decimal? EstimatedCost { get; init; }

    public bool IsAvailable => InputTokens is not null || OutputTokens is not null || TotalTokens is not null;

    /// <summary>
    /// Soma o consumo das etapas que o informaram. O custo só é somado se todas essas etapas tiverem custo:
    /// um total parcial seria menor que o real e enganaria quem o lê.
    /// </summary>
    public static TokenUsage Sum(IEnumerable<TokenUsage> usages)
    {
        var available = usages.Where(usage => usage.IsAvailable).ToList();
        if (available.Count == 0)
        {
            return new TokenUsage();
        }

        return new TokenUsage
        {
            InputTokens = SumOf(available, usage => usage.InputTokens),
            OutputTokens = SumOf(available, usage => usage.OutputTokens),
            TotalTokens = SumOf(available, usage => usage.TotalTokens),
            CacheReadTokens = SumOf(available, usage => usage.CacheReadTokens),
            CacheWriteTokens = SumOf(available, usage => usage.CacheWriteTokens),
            EstimatedCost = available.All(usage => usage.EstimatedCost is not null)
                ? available.Sum(usage => usage.EstimatedCost!.Value)
                : null,
        };
    }

    private static long? SumOf(List<TokenUsage> usages, Func<TokenUsage, long?> selector) =>
        usages.Any(usage => selector(usage) is not null) ? usages.Sum(usage => selector(usage) ?? 0) : null;
}

/// <summary>
/// Chaves de <c>UsageDetails.AdditionalCounts</c> (Microsoft.Extensions.AI) que a plataforma lê.
/// </summary>
public static class UsageCountKeys
{
    /// <summary>Tokens gravados no prompt cache. Nome definido pelo cliente <c>IChatClient</c> do SDK da Anthropic.</summary>
    public const string CacheCreationInputTokens = "CacheCreationInputTokens";

    /// <summary>
    /// Custo estimado em nanodólares (1e-9 US$), calculado chamada a chamada pelo provedor. É um inteiro porque
    /// <c>AdditionalCounts</c> só guarda <c>long</c>, e assim o loop de ferramentas soma o custo de todas as chamadas.
    /// </summary>
    public const string EstimatedCostNanoUsd = "EstimatedCostNanoUsd";
}
