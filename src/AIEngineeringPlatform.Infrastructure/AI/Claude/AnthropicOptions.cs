namespace AIEngineeringPlatform.Infrastructure.AI.Claude;

/// <summary>Configuração do provedor Claude (seção "AI:Anthropic").</summary>
internal sealed class AnthropicOptions
{
    public const string SectionName = "AI:Anthropic";

    /// <summary>
    /// Chave da API. Use User Secrets ou a variável AI__Anthropic__ApiKey, nunca o appsettings.json.
    /// Vazia, o SDK procura ANTHROPIC_API_KEY e o login feito com "ant auth login".
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>Modelo dos agentes que não definem "Model".</summary>
    public string DefaultModel { get; set; } = "claude-opus-5-5";

    /// <summary>
    /// Limite de tokens por resposta. Uma resposta cortada pelo limite quebra o JSON do contrato, então
    /// é melhor sobrar do que faltar.
    /// </summary>
    public int MaxOutputTokens { get; set; } = 16000;

    /// <summary>
    /// Modelo que atende a chamada quando o principal recusa por classificador de segurança. Vazio desativa.
    /// </summary>
    public string? RefusalFallbackModel { get; set; } = "claude-opus-4-8";

    /// <summary>
    /// Preços por modelo, em dólares por milhão de tokens, usados para estimar o custo de cada etapa.
    /// Um modelo fora da tabela tem o consumo registrado, mas sem custo.
    /// </summary>
    public Dictionary<string, AnthropicModelPricing> Pricing { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Preços em dólares por milhão de tokens (US$/MTok).</summary>
internal class AnthropicPriceRates
{
    /// <summary>Entrada sem cache.</summary>
    public decimal Input { get; set; }

    /// <summary>Gravação no cache de 5 minutos.</summary>
    public decimal CacheWrite { get; set; }

    /// <summary>Leitura do cache (cache hit).</summary>
    public decimal CacheRead { get; set; }

    public decimal Output { get; set; }
}

/// <summary>
/// Preços de um modelo. Alguns modelos, como o Claude Haiku 5.5, cobram mais caro toda a chamada cujo prompt
/// (entrada, leituras e gravações de cache) passa de um limite: <see cref="LongPromptAboveTokens"/>.
/// </summary>
internal sealed class AnthropicModelPricing : AnthropicPriceRates
{
    public long? LongPromptAboveTokens { get; set; }

    public AnthropicPriceRates? LongPrompt { get; set; }

    /// <summary>A faixa de preço de uma chamada com <paramref name="promptTokens"/> tokens de prompt.</summary>
    public AnthropicPriceRates RatesFor(long promptTokens) =>
        LongPromptAboveTokens is { } threshold && LongPrompt is { } longPrompt && promptTokens > threshold ? longPrompt : this;
}
