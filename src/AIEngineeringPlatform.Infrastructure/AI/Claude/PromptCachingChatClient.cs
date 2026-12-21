using Anthropic.Models.Messages;
using Microsoft.Extensions.AI;

namespace AIEngineeringPlatform.Infrastructure.AI.Claude;

/// <summary>
/// Liga o prompt caching automático da Anthropic em toda chamada: o <c>cache_control</c> no nível do
/// request faz a API gravar o prefixo da conversa e reaproveitá-lo na chamada seguinte.
/// </summary>
/// <remarks>
/// No loop de ferramentas, cada chamada reenvia a conversa inteira (instruções, ferramentas, contexto e
/// todas as leituras de arquivo anteriores). Sem cache, esse prefixo é cobrado a preço cheio a cada volta.
/// Com cache, a parte repetida custa cerca de 10% do preço de entrada.
///
/// O parâmetro vai por <see cref="ChatOptions.RawRepresentationFactory"/>. O cliente do SDK preenche
/// <c>messages</c>, <c>system</c>, <c>tools</c> e <c>output_config</c> a partir das opções, mas mantém
/// <c>model</c> e <c>max_tokens</c> como vieram, por isso os dois são definidos aqui.
/// </remarks>
internal sealed class PromptCachingChatClient(IChatClient innerClient, string model, int maxOutputTokens)
    : DelegatingChatClient(innerClient)
{
    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        base.GetResponseAsync(messages, WithCaching(options), cancellationToken);

    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        base.GetStreamingResponseAsync(messages, WithCaching(options), cancellationToken);

    private ChatOptions WithCaching(ChatOptions? options)
    {
        if (options?.RawRepresentationFactory is not null)
        {
            // Quem chamou já monta os parâmetros: não sobrescrever.
            return options;
        }

        var result = options?.Clone() ?? new ChatOptions();
        var effectiveModel = result.ModelId ?? model;
        var effectiveMaxTokens = result.MaxOutputTokens ?? maxOutputTokens;

        result.RawRepresentationFactory = _ => new MessageCreateParams
        {
            Model = effectiveModel,
            MaxTokens = effectiveMaxTokens,
            Messages = [],
            CacheControl = new CacheControlEphemeral(),
        };

        return result;
    }
}
