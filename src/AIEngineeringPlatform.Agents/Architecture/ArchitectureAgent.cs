using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace AIEngineeringPlatform.Agents.Architecture;

internal static class ArchitectureAgent
{
    public static AIAgent Create(IChatClient chatClient, ILoggerFactory loggerFactory) =>
        new ChatClientAgent(
            chatClient,
            new ChatClientAgentOptions
            {
                Id = AgentIds.Architecture,
                Name = "Architecture Agent",
                Description = "Propõe a solução técnica a partir dos requisitos.",
                ChatOptions = new ChatOptions { Instructions = AgentInstructions.Compose(ArchitectureInstructions.Text) },
            },
            loggerFactory);
}
