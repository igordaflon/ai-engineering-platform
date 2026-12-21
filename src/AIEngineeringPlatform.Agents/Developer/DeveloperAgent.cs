using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace AIEngineeringPlatform.Agents.Developer;

internal static class DeveloperAgent
{
    public static AIAgent Create(IChatClient chatClient, ILoggerFactory loggerFactory) =>
        new ChatClientAgent(
            chatClient,
            new ChatClientAgentOptions
            {
                Id = AgentIds.Developer,
                Name = "Developer Agent",
                Description = "Elabora a proposta de implementação da solução.",
                ChatOptions = new ChatOptions { Instructions = AgentInstructions.Compose(DeveloperInstructions.Text) },
            },
            loggerFactory);
}
