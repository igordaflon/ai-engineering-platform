using System.Runtime.CompilerServices;
using System.Text.Json;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Specifications;
using Microsoft.Extensions.AI;

namespace AIEngineeringPlatform.Infrastructure.AI.Demo;

/// <summary>
/// <see cref="IChatClient"/> determinístico. Lê o contexto da própria mensagem recebida, como um modelo
/// real faria; por isso, uma falha na passagem de contexto aparece no resultado.
/// </summary>
internal sealed class DemoChatClient(string agentId, string model, DemoOptions demoOptions) : IChatClient
{
    private readonly ChatClientMetadata _metadata = new("demo", defaultModelId: model);

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        await Task.Delay(Math.Max(0, demoOptions.ResponseDelayMilliseconds), cancellationToken);

        if (string.Equals(demoOptions.FailAgent, agentId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Falha simulada no agente {agentId} (AI:Demo:FailAgent).");
        }

        // Os agentes da spec recebem outro contrato de entrada.
        if (AgentIds.Specification.Contains(agentId))
        {
            var specContext = ReadInput<SpecificationContext>(messages);
            return Respond(agentId switch
            {
                AgentIds.SpecWriter => DemoSpecification.Write(specContext),
                AgentIds.SpecClarifier => DemoSpecification.Clarify(specContext),
                _ => DemoSpecification.Assess(specContext),
            });
        }

        var context = ReadInput<FeatureDeliveryContext>(messages);

        // Com repositório, o Developer simulado usa a ferramenta real de escrita, como um modelo faria.
        // Isso exercita a invocação de ferramentas, as regras de caminho e o commit, sem custo.
        if (agentId == AgentIds.Developer && HasTool(options, DemoImplementation.WriteTool))
        {
            if (!messages.Any(message => message.Contents.OfType<FunctionResultContent>().Any()))
            {
                return new ChatResponse(new ChatMessage(ChatRole.Assistant, [DemoImplementation.WriteProposal(context)])) { ModelId = model };
            }

            var proposal = DemoImplementation.Create(context);
            return Respond(proposal with
            {
                Summary = proposal.Summary.Replace("Nenhum arquivo foi alterado.", "A proposta foi gravada num documento no repositório.", StringComparison.Ordinal),
                ChangedFiles = [DemoImplementation.ProposalFile(context)],
            });
        }

        return Respond(CreateResult(context));
    }

    // Usage fica nulo de propósito: não houve consumo de tokens.
    private ChatResponse Respond(object result) =>
        new(new ChatMessage(ChatRole.Assistant, JsonSerializer.Serialize(result, FeatureDeliveryJson.Options))) { ModelId = model };

    private static bool HasTool(ChatOptions? options, string name) =>
        options?.Tools?.Any(tool => tool.Name == name) == true;

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        foreach (var update in response.ToChatResponseUpdates())
        {
            yield return update;
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is not null ? null
        : serviceType == typeof(ChatClientMetadata) ? _metadata
        : serviceType.IsInstanceOfType(this) ? this
        : null;

    public void Dispose()
    {
    }

    private object CreateResult(FeatureDeliveryContext context) => agentId switch
    {
        AgentIds.Requirements => DemoRequirements.Create(context),
        AgentIds.Architecture => DemoArchitecture.Create(context),
        AgentIds.Developer => DemoImplementation.Create(context),
        AgentIds.QA => DemoQa.Create(context),
        AgentIds.CodeReviewer => DemoCodeReview.Create(context, demoOptions.ForceChangesRequired && context.Correction is null),
        _ => throw new NotSupportedException($"O DemoProvider não simula o agente {agentId}."),
    };

    private static T ReadInput<T>(IEnumerable<ChatMessage> messages)
    {
        var input = messages.LastOrDefault(message => message.Role == ChatRole.User)?.Text
            ?? throw new InvalidOperationException("O DemoProvider não recebeu a mensagem com o contexto.");
        return JsonSerializer.Deserialize<T>(input, FeatureDeliveryJson.Options)
            ?? throw new InvalidOperationException("O DemoProvider recebeu um contexto vazio.");
    }
}
