using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Infrastructure.AI;
using AIEngineeringPlatform.Infrastructure.AI.Claude;
using AIEngineeringPlatform.Infrastructure.AI.Demo;
using AIEngineeringPlatform.Core.Integrations;
using AIEngineeringPlatform.Infrastructure.Integrations.GitHub;
using AIEngineeringPlatform.Infrastructure.Integrations.Jira;
using AIEngineeringPlatform.Infrastructure.Persistence;
using AIEngineeringPlatform.Core.Specifications;
using AIEngineeringPlatform.Core.Workspaces;
using AIEngineeringPlatform.Infrastructure.Projects;
using AIEngineeringPlatform.Infrastructure.Workspaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        AddPersistence(services, configuration);
        AddAiProviders(services, configuration);

        services.Configure<SquadOptions>(configuration.GetSection(SquadOptions.SectionName));
        services.Configure<AutomationOptions>(configuration.GetSection(AutomationOptions.SectionName));
        services.Configure<ApprovalOptions>(configuration.GetSection(ApprovalOptions.SectionName));
        services.AddSingleton(provider =>
        {
            try
            {
                return ApprovalPolicy.FromOptions(provider.GetRequiredService<IOptions<ApprovalOptions>>().Value);
            }
            catch (InvalidOperationException exception)
            {
                throw new PlatformConfigurationException(exception.Message);
            }
        });
        services.AddSingleton<IProjectContextLoader, ProjectContextLoader>();
        services.AddSingleton<IWorkspaceManager, GitWorkspaceManager>();
        services.AddSingleton<ICommandRunner, ShellCommandRunner>();

        // Integrações: a configuração só é exigida quando a execução usa um card ou abre um PR.
        services.Configure<JiraOptions>(configuration.GetSection(JiraOptions.SectionName));
        services.Configure<GitHubOptions>(configuration.GetSection(GitHubOptions.SectionName));
        services.AddSingleton<IWorkItemTracker, JiraWorkItemTracker>();
        services.AddSingleton<IPullRequestPublisher, GitHubPullRequestPublisher>();
        return services;
    }

    /// <summary>Valida a configuração dos provedores e aplica as migrations pendentes.</summary>
    public static async Task InitializeInfrastructureAsync(
        this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        services.GetRequiredService<AgentProviderResolver>();

        // Uma política de aprovação inválida impede a plataforma de subir, em vez de falhar na primeira assinatura.
        services.GetRequiredService<ApprovalPolicy>();

        var databasePath = services.GetRequiredService<IOptions<PersistenceOptions>>().Value.ResolveDatabasePath();
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);

        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Database;
        await database.MigrateAsync(cancellationToken);

        // WAL deixa o painel ler enquanto uma execução grava, em vez de esperar a escrita terminar.
        // A opção fica gravada no arquivo do banco.
        await database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
    }

    private static void AddPersistence(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PersistenceOptions>(configuration.GetSection(PersistenceOptions.SectionName));
        services.AddDbContext<PlatformDbContext>((provider, options) =>
        {
            var persistence = provider.GetRequiredService<IOptions<PersistenceOptions>>().Value;
            options.UseSqlite($"Data Source={persistence.ResolveDatabasePath()}");
        });
        services.AddScoped<IExecutionRepository, ExecutionRepository>();
        services.AddScoped<ISpecificationRepository, SpecificationRepository>();
    }

    private static void AddAiProviders(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AiOptions>(configuration.GetSection(AiOptions.SectionName));
        services.Configure<DemoOptions>(configuration.GetSection(DemoOptions.SectionName));
        services.Configure<AnthropicOptions>(configuration.GetSection(AnthropicOptions.SectionName));

        // Novos provedores (Foundry, MuleSoft AI Gateway) entram aqui.
        services.AddSingleton<IAiProvider, DemoProvider>();
        services.AddSingleton<IAiProvider, AnthropicProvider>();
        services.AddSingleton<AgentProviderResolver>();

        foreach (var agentId in AgentIds.All)
        {
            services.AddKeyedSingleton(
                agentId, (provider, _) => provider.GetRequiredService<AgentProviderResolver>().CreateChatClient(agentId));
            services.AddKeyedSingleton(
                agentId, (provider, _) => provider.GetRequiredService<AgentProviderResolver>().GetInfo(agentId));
        }
    }
}
