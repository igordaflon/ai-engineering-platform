using Anthropic;
using Anthropic.Helpers;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Infrastructure.AI.Claude;

/// <summary>
/// Claude pela API da Anthropic, com o SDK oficial. Um único <see cref="AnthropicClient"/> atende todos
/// os agentes; cada agente recebe um <see cref="IChatClient"/> para o seu modelo.
/// </summary>
internal sealed class AnthropicProvider(IOptions<AnthropicOptions> options) : IAiProvider, IDisposable
{
    private readonly AnthropicOptions _options = options.Value;

    // Criado só quando um agente usa este provedor: uma execução 100% Demo não exige credenciais.
    private readonly Lazy<AnthropicClient> _client = new(() => CreateClient(options.Value));

    public string Name => "Anthropic";

    public bool IsSimulated => false;

    public string DefaultModel => _options.DefaultModel;

    public IChatClient CreateChatClient(string agentId, string model)
    {
        IChatClient client = new PromptCachingChatClient(
            _client.Value.AsIChatClient(model, defaultMaxOutputTokens: _options.MaxOutputTokens),
            model,
            _options.MaxOutputTokens);

        // Sem preço para o modelo, o consumo é registrado sem custo.
        return _options.Pricing.TryGetValue(model, out var pricing) ? new UsageCostChatClient(client, pricing) : client;
    }

    public void Dispose()
    {
        if (_client.IsValueCreated)
        {
            _client.Value.Dispose();
        }
    }

    private static AnthropicClient CreateClient(AnthropicOptions options)
    {
        // Recusa de classificador de segurança: a mesma chamada é repetida no modelo de contingência.
        var handlers = options.RefusalFallbackModel is { Length: > 0 } fallback
            ? [new BetaRefusalFallbackHandler { Fallbacks = [new(fallback)] }]
            : Array.Empty<BetaRefusalFallbackHandler>();

        return options.ApiKey is { Length: > 0 } apiKey
            ? new AnthropicClient { ApiKey = apiKey, Handlers = handlers }
            : new AnthropicClient { Handlers = handlers };
    }
}
