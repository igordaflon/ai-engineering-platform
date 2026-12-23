using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace AIEngineeringPlatform.Agents.Specs;

internal static class SpecAgents
{
    public static AIAgent CreateWriter(IChatClient chatClient, ILoggerFactory loggerFactory) => Create(
        chatClient, loggerFactory, AgentIds.SpecWriter, "Spec Writer Agent",
        "Gera o primeiro rascunho da spec a partir do card e do repositório.", SpecInstructions.Writer);

    public static AIAgent CreateClarifier(IChatClient chatClient, ILoggerFactory loggerFactory) => Create(
        chatClient, loggerFactory, AgentIds.SpecClarifier, "Spec Clarifier Agent",
        "Incorpora respostas, rejeições e achados do quality numa nova revisão da spec.", SpecInstructions.Clarifier);

    public static AIAgent CreateQuality(IChatClient chatClient, ILoggerFactory loggerFactory) => Create(
        chatClient, loggerFactory, AgentIds.SpecQuality, "Spec Quality Agent",
        "Avalia se a spec está pronta para ser assinada.", SpecInstructions.Quality);

    private static ChatClientAgent Create(
        IChatClient chatClient, ILoggerFactory loggerFactory, string id, string name, string description, string instructions) =>
        new(
            chatClient,
            new ChatClientAgentOptions
            {
                Id = id,
                Name = name,
                Description = description,
                ChatOptions = new ChatOptions { Instructions = instructions },
            },
            loggerFactory);
}
