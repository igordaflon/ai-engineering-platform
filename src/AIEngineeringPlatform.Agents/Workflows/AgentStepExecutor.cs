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
        var output = StructuredOutput.FinalText(response);
        await context.AddEventAsync(new AgentRespondedEvent(Id, output, response.Usage), cancellationToken);

        return applyResult(message, StructuredOutput.Read<TResult>(response, output, Id));
    }
}
