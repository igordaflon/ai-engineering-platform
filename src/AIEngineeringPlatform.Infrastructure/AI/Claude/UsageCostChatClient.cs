using AIEngineeringPlatform.Core.Executions;
using Microsoft.Extensions.AI;

namespace AIEngineeringPlatform.Infrastructure.AI.Claude;

/// <summary>
/// Estima o custo de cada chamada ao Claude e o grava em <c>Usage.AdditionalCounts</c>
/// (<see cref="UsageCountKeys.EstimatedCostNanoUsd"/>).
/// </summary>
/// <remarks>
/// O custo é calculado chamada a chamada, e não sobre o total da etapa, por dois motivos: o loop de ferramentas
/// faz várias chamadas, e alguns modelos mudam de faixa de preço conforme o tamanho do prompt de cada chamada.
/// O <c>FunctionInvokingChatClient</c> do agente soma os <c>AdditionalCounts</c> de todas elas.
///
/// Na resposta do SDK, <c>InputTokenCount</c> já inclui as leituras (<c>CachedInputTokenCount</c>) e as
/// gravações de cache (<see cref="UsageCountKeys.CacheCreationInputTokens"/>). Só a diferença é entrada sem cache.
/// </remarks>
internal sealed class UsageCostChatClient(IChatClient innerClient, AnthropicModelPricing pricing)
    : DelegatingChatClient(innerClient)
{
    private const decimal NanoUsdPerUsd = 1_000_000_000m;

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await base.GetResponseAsync(messages, options, cancellationToken);
        if (response.Usage is { } usage)
        {
            usage.AdditionalCounts ??= [];
            usage.AdditionalCounts[UsageCountKeys.EstimatedCostNanoUsd] = (long)Math.Round(EstimateUsd(usage) * NanoUsdPerUsd);
        }

        return response;
    }

    // Streaming não é usado pelos agentes; as respostas passam sem estimativa de custo.

    internal decimal EstimateUsd(UsageDetails usage)
    {
        var input = usage.InputTokenCount ?? 0;
        var cacheRead = usage.CachedInputTokenCount ?? 0;
        var cacheWrite = usage.AdditionalCounts?.GetValueOrDefault(UsageCountKeys.CacheCreationInputTokens) ?? 0;
        var uncached = Math.Max(0, input - cacheRead - cacheWrite);
        var rates = pricing.RatesFor(input);

        return ((uncached * rates.Input)
            + (cacheWrite * rates.CacheWrite)
            + (cacheRead * rates.CacheRead)
            + ((usage.OutputTokenCount ?? 0) * rates.Output)) / 1_000_000m;
    }
}
