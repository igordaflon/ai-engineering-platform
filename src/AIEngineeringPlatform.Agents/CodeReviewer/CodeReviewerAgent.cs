using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace AIEngineeringPlatform.Agents.CodeReviewer;

internal static class CodeReviewerAgent
{
    public static AIAgent Create(IChatClient chatClient, ILoggerFactory loggerFactory) =>
        new ChatClientAgent(
            chatClient,
            new ChatClientAgentOptions
            {
                Id = AgentIds.CodeReviewer,
                Name = "Code Reviewer Agent",
                Description = "Revisa tecnicamente a solução, considerando todas as etapas anteriores.",
                ChatOptions = new ChatOptions { Instructions = AgentInstructions.Compose(CodeReviewerInstructions.Text) },
            },
            loggerFactory);
}
