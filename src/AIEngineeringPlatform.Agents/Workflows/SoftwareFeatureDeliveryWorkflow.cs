using AIEngineeringPlatform.Agents.Tools;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Workspaces;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace AIEngineeringPlatform.Agents.Workflows;

/// <summary>Recursos de uma execução com repositório: a cópia de trabalho e o que os agentes podem fazer nela.</summary>
internal sealed record WorkspaceResources(
    RepositoryWorkspace Workspace,
    IReadOnlyDictionary<string, string> Commands,
    WorkspaceTools Tools);

/// <summary>
/// Definição do workflow Software Feature Delivery (documentado em workflows/feature-delivery.md).
/// A coordenação é feita pelo Microsoft Agent Framework.
/// </summary>
internal sealed class SoftwareFeatureDeliveryWorkflow(IServiceProvider services)
{
    public const string Name = "Software Feature Delivery";

    private const string Description =
        "Transforma uma demanda em requisitos, arquitetura, implementação, testes, verificação e revisão técnica.";

    /// <summary>
    /// Monta uma instância por execução; os agentes e seus clientes de IA são reutilizados.
    /// Sem repositório, os agentes apenas propõem, e não há verificação nem rodada de correção.
    /// Com spec aprovada, a primeira etapa é da plataforma: os requisitos vêm da spec, sem o Requirements Agent.
    /// </summary>
    public Workflow Build(WorkspaceResources? resources, ApprovedSpecification? spec = null)
    {
        var tools = resources?.Tools;
        Executor requirements = spec is null
            ? Step<RequirementsResult>(AgentIds.Requirements, AgentIds.Requirements, null,
                (context, result) => context with { Requirements = result })
            : new SpecificationExecutor(spec);
        var architecture = Step<ArchitectureResult>(AgentIds.Architecture, AgentIds.Architecture, tools?.ReadOnly(),
            (context, result) => context with { Architecture = result });
        var developer = Step<ImplementationResult>(AgentIds.Developer, AgentIds.Developer, tools?.Writer(),
            (context, result) => context with { Implementation = result });
        var qa = Step<QaResult>(AgentIds.QA, AgentIds.QA, tools?.Writer(),
            (context, result) => context with { Qa = result });
        var codeReviewer = Step<CodeReviewResult>(AgentIds.CodeReviewer, AgentIds.CodeReviewer, tools?.Reviewer(),
            (context, result) => context with { Review = result });

        var builder = new WorkflowBuilder(requirements)
            .WithName(Name)
            .WithDescription(Description)
            .AddEdge(requirements, architecture)
            .AddEdge(architecture, developer)
            .AddEdge(developer, qa);

        if (resources is null)
        {
            return builder.AddEdge(qa, codeReviewer).WithOutputFrom(codeReviewer).Build();
        }

        // Com repositório: a plataforma verifica o código antes da revisão. Se a revisão pedir ajustes,
        // o Developer faz uma rodada de correção, seguida de nova verificação e da revisão final.
        var verification = Verification(StepIds.Verification, resources);
        var correction = Step<ImplementationResult>(StepIds.Correction, AgentIds.Developer, tools!.Writer(),
            (context, result) => context with { Correction = result });
        var finalVerification = Verification(StepIds.FinalVerification, resources);
        var finalReview = Step<CodeReviewResult>(StepIds.FinalReview, AgentIds.CodeReviewer, tools.Reviewer(),
            (context, result) => context with { FinalReview = result });

        return builder
            .AddEdge(qa, verification)
            .AddEdge(verification, codeReviewer)
            .AddEdge<FeatureDeliveryContext>(codeReviewer, correction, context => context?.Review?.Verdict == ReviewVerdict.ChangesRequired)
            .AddEdge(correction, finalVerification)
            .AddEdge(finalVerification, finalReview)
            .WithOutputFrom(codeReviewer, finalReview)
            .Build();
    }

    private AgentStepExecutor<TResult> Step<TResult>(
        string stepId,
        string agentId,
        IList<AITool>? tools,
        Func<FeatureDeliveryContext, TResult, FeatureDeliveryContext> applyResult) =>
        new(stepId, services.GetRequiredKeyedService<AIAgent>(agentId), tools, applyResult);

    private VerificationExecutor Verification(string stepId, WorkspaceResources resources) =>
        new(stepId, resources.Workspace, resources.Commands,
            services.GetRequiredService<ICommandRunner>(), services.GetRequiredService<IWorkspaceManager>());
}
