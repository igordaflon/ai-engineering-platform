using System.Text.Json;
using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

namespace AIEngineeringPlatform.Agents.Workflows;

/// <summary>
/// Etapa do workflow: envia o contexto ao agente, obtém um <typeparamref name="TResult"/> tipado e
/// devolve o contexto acrescido do resultado, que o Agent Framework encaminha à próxima etapa.
/// </summary>
/// <param name="stepId">Identificador da etapa no workflow e no histórico.</param>
/// <param name="tools">Ferramentas desta execução. Nulo quando não há repositório.</param>
internal sealed class AgentStepExecutor<TResult>(
    string stepId,
    AIAgent agent,
    IList<AITool>? tools,
    Func<FeatureDeliveryContext, TResult, FeatureDeliveryContext> applyResult)
    : Executor<FeatureDeliveryContext, FeatureDeliveryContext>(stepId)
{
    private static readonly ChatResponseFormat ResponseFormat = StructuredOutput.For<TResult>(FeatureDeliveryJson.Options);

    public override async ValueTask<FeatureDeliveryContext> HandleAsync(
        FeatureDeliveryContext message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        var input = JsonSerializer.Serialize(message, FeatureDeliveryJson.Options);
        await context.AddEventAsync(new AgentStepStartedEvent(Id, agent.Id, input), cancellationToken);

        // O formato é montado aqui, e não por RunAsync<TResult>, para enviar o schema sem $ref internos
        // (ver StructuredOutput). O resultado é lido do texto em ReadResult.
        var chatOptions = new ChatOptions { ResponseFormat = ResponseFormat };
        if (tools is { Count: > 0 })
        {
            chatOptions.Tools = tools;
        }

        var response = await agent.RunAsync(
            input, options: new ChatClientAgentRunOptions(chatOptions), cancellationToken: cancellationToken);

        // Num loop com ferramentas, o agente pode escrever comentários entre as chamadas. O resultado é a
        // última mensagem do assistente com texto, e não a concatenação de todas.
        var output = FinalText(response) ?? string.Empty;
        await context.AddEventAsync(new AgentRespondedEvent(Id, output, response.Usage), cancellationToken);

        return applyResult(message, ReadResult(response, output));
    }

    private static string? FinalText(AgentResponse response) =>
        response.Messages.LastOrDefault(item => item.Role == ChatRole.Assistant && !string.IsNullOrWhiteSpace(item.Text))?.Text.Trim();

    private TResult ReadResult(AgentResponse response, string output)
    {
        if (response.Messages.LastOrDefault()?.Contents.OfType<FunctionCallContent>().Any() == true)
        {
            throw new InvalidOperationException(
                $"O agente da etapa {Id} atingiu o limite de chamadas de ferramenta sem concluir o trabalho.");
        }

        try
        {
            return JsonSerializer.Deserialize<TResult>(StripCodeFence(output), FeatureDeliveryJson.Options)
                ?? throw new JsonException("Resposta vazia.");
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                $"A resposta da etapa {Id} não segue o contrato {typeof(TResult).Name}: {exception.Message}", exception);
        }
    }

    /// <summary>Alguns modelos envolvem o JSON em ```json ... ```, mesmo com saída estruturada.</summary>
    private static string StripCodeFence(string text)
    {
        if (!text.StartsWith("```", StringComparison.Ordinal))
        {
            return text;
        }

        var start = text.IndexOf('\n');
        var end = text.LastIndexOf("```", StringComparison.Ordinal);
        return start >= 0 && end > start ? text[(start + 1)..end].Trim() : text;
    }
}
