using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace AIEngineeringPlatform.Agents.QA;

internal static class QAAgent
{
    public static AIAgent Create(IChatClient chatClient, ILoggerFactory loggerFactory) =>
        new ChatClientAgent(
            chatClient,
            new ChatClientAgentOptions
            {
                Id = AgentIds.QA,
                Name = "QA Agent",
                Description = "Avalia a solução proposta e define os cenários de validação.",
                ChatOptions = new ChatOptions { Instructions = AgentInstructions.Compose(QAInstructions.Text) },
            },
            loggerFactory);
}
