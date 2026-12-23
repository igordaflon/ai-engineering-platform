using AIEngineeringPlatform.Agents.Architecture;
using AIEngineeringPlatform.Agents.Automation;
using AIEngineeringPlatform.Agents.CodeReviewer;
using AIEngineeringPlatform.Agents.Developer;
using AIEngineeringPlatform.Agents.QA;
using AIEngineeringPlatform.Agents.Requirements;
using AIEngineeringPlatform.Agents.Specs;
using AIEngineeringPlatform.Agents.Workflows;
using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AIEngineeringPlatform.Agents;

public static class AgentsServiceCollectionExtensions
{
    /// <summary>
    /// Registra os agentes e o workflow. Requer, por agente, um <see cref="IChatClient"/> e um
    /// AgentProviderInfo registrados com a chave do agente, além de um IExecutionRepository.
    /// </summary>
    public static IServiceCollection AddSoftwareFeatureDelivery(this IServiceCollection services) => services
        .AddAgent(AgentIds.Requirements, RequirementsAgent.Create)
        .AddAgent(AgentIds.Architecture, ArchitectureAgent.Create)
        .AddAgent(AgentIds.Developer, DeveloperAgent.Create)
        .AddAgent(AgentIds.QA, QAAgent.Create)
        .AddAgent(AgentIds.CodeReviewer, CodeReviewerAgent.Create)
        .AddAgent(AgentIds.SpecWriter, SpecAgents.CreateWriter)
        .AddAgent(AgentIds.SpecClarifier, SpecAgents.CreateClarifier)
        .AddAgent(AgentIds.SpecQuality, SpecAgents.CreateQuality)
        .AddScoped<FeatureDeliveryService>()
        .AddScoped<SpecificationService>()
        .AddSingleton<SpecWorkItemNotifier>()
        .AddSingleton<SquadAutomationStatus>();

    /// <summary>
    /// Automação pelo Jira: consome a coluna Automation:ReadyStatus enquanto o host estiver rodando.
    /// Requer <see cref="AddSoftwareFeatureDelivery"/>.
    /// </summary>
    public static IServiceCollection AddSquadAutomation(this IServiceCollection services) =>
        services.AddHostedService<SquadQueueWorker>();

    /// <summary>
    /// Esteira da spec: consome a coluna Automation:SpecRequestStatus e executa rascunho, clarify e quality.
    /// Requer <see cref="AddSoftwareFeatureDelivery"/>.
    /// </summary>
    public static IServiceCollection AddSpecAutomation(this IServiceCollection services) =>
        services.AddHostedService<SpecWorker>();

    /// <summary>
    /// Limite de idas e voltas com ferramentas numa mesma etapa. Implementar uma funcionalidade exige ler,
    /// editar e rodar build e testes várias vezes; o padrão do framework (40) é curto para isso.
    /// </summary>
    private const int MaxToolIterations = 80;

    private static IServiceCollection AddAgent(
        this IServiceCollection services, string agentId, Func<IChatClient, ILoggerFactory, AIAgent> create) =>
        services.AddKeyedSingleton(agentId, (provider, _) =>
        {
            var loggerFactory = provider.GetRequiredService<ILoggerFactory>();
            var chatClient = provider.GetRequiredKeyedService<IChatClient>(agentId)
                .AsBuilder()
                .UseFunctionInvocation(loggerFactory, invocation =>
                {
                    invocation.MaximumIterationsPerRequest = MaxToolIterations;
                    invocation.MaximumConsecutiveErrorsPerRequest = 5;
                    // As ferramentas são da própria plataforma: o detalhe do erro ajuda o agente a se corrigir.
                    invocation.IncludeDetailedErrors = true;
                })
                .Build();
            return create(chatClient, loggerFactory);
        });
}
