using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace AIEngineeringPlatform.Agents.Requirements;

internal static class RequirementsAgent
{
    public static AIAgent Create(IChatClient chatClient, ILoggerFactory loggerFactory) =>
        new ChatClientAgent(
            chatClient,
            new ChatClientAgentOptions
            {
                Id = AgentIds.Requirements,
                Name = "Requirements Agent",
                Description = "Transforma a demanda recebida em requisitos estruturados.",
                ChatOptions = new ChatOptions { Instructions = AgentInstructions.Compose(RequirementsInstructions.Text) },
            },
            loggerFactory);
}
