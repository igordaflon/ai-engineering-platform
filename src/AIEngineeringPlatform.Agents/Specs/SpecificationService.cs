using System.Text.Json;
using AIEngineeringPlatform.Agents.Tools;
using AIEngineeringPlatform.Agents.Workflows;
using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Integrations;
using AIEngineeringPlatform.Core.Specifications;
using AIEngineeringPlatform.Core.Workspaces;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AIEngineeringPlatform.Agents.Specs;

/// <summary>
/// Cria a spec a partir do card e executa a etapa de agente em que ela estiver: rascunho, clarify ou quality.
/// Cada chamada de agente é registrada como uma execução, com entrada, saída e consumo, como no workflow.
/// </summary>
public sealed class SpecificationService(
    ISpecificationRepository specifications,
    IExecutionRepository executions,
    IProjectContextLoader projectLoader,
    IWorkspaceManager workspaceManager,
    ICommandRunner commandRunner,
    ApprovalPolicy policy,
    IServiceProvider services,
    ILogger<SpecificationService> logger)
{
    /// <summary>Nome gravado nas execuções dos agentes da spec, para separá-las das de desenvolvimento.</summary>
    public const string WorkflowName = "Specification";

    private static readonly ChatResponseFormat DraftFormat = StructuredOutput.For<SpecDraft>(FeatureDeliveryJson.Options);
    private static readonly ChatResponseFormat QualityFormat = StructuredOutput.For<SpecQualityAssessment>(FeatureDeliveryJson.Options);

    /// <returns>A spec em andamento do card, ou uma nova; e se ela foi criada agora.</returns>
    public async Task<(Specification Specification, bool Created)> CreateFromWorkItemAsync(
        WorkItem card, string repository, CancellationToken cancellationToken)
    {
        if (await specifications.FindActiveByWorkItemAsync(card.Key, cancellationToken) is { } existing)
        {
            return (existing, false);
        }

        var specification = Specification.Create(card, repository);
        await specifications.AddAsync(specification, cancellationToken);
        logger.LogInformation("Spec {SpecificationId} criada para {Key}.", specification.Id, card.Key);
        return (specification, true);
    }

    /// <summary>Executa a etapa de agente pendente da spec. Uma falha do agente deixa a spec em Failed.</summary>
    /// <returns>O estado antes e depois, ou nulo quando a spec não estava esperando um agente.</returns>
    /// <exception cref="SpecificationConcurrencyException">Uma pessoa alterou a spec durante a etapa; o resultado foi descartado.</exception>
    public async Task<SpecStageOutcome?> RunPendingStageAsync(Guid specificationId, CancellationToken cancellationToken)
    {
        var specification = await specifications.FindAsync(specificationId, cancellationToken);
        if (specification is not { IsAwaitingAgent: true })
        {
            return null;
        }

        using var scope = logger.BeginScope("Specification {SpecificationId}", specification.Id);
        var before = specification.Status;
        try
        {
            switch (before)
            {
                case SpecificationStatus.Drafting:
                    specification.RecordDraft(await RunWithRepositoryAsync<SpecDraft>(specification, AgentIds.SpecWriter, DraftFormat, cancellationToken));
                    break;

                case SpecificationStatus.Clarifying:
                    specification.RecordClarification(await RunWithRepositoryAsync<SpecDraft>(specification, AgentIds.SpecClarifier, DraftFormat, cancellationToken));
                    break;

                case SpecificationStatus.QualityReview:
                    specification.RecordQuality(await EvaluateQualityAsync(specification, cancellationToken), policy);
                    break;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not SpecificationConcurrencyException)
        {
            logger.LogError(exception, "Falha na etapa {Status} da spec {SpecificationId}.", before, specification.Id);
            specification.Fail(exception.Message);
        }

        await specifications.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Spec {SpecificationId}: {Before} → {After}.", specification.Id, before, specification.Status);
        return new SpecStageOutcome(specification, before);
    }

    /// <summary>
    /// Verificações fixas primeiro. Se elas já reprovam, o agente não é chamado: o clarify trata os achados
    /// fixos antes, e a rodada não gasta tokens à toa.
    /// </summary>
    private async Task<IReadOnlyList<QualityFinding>> EvaluateQualityAsync(Specification specification, CancellationToken cancellationToken)
    {
        var findings = SpecQualityRules.Evaluate(specification).ToList();
        if (findings.Count > 0)
        {
            logger.LogInformation("Verificações fixas reprovaram a spec {SpecificationId} com {Count} achados.", specification.Id, findings.Count);
            return findings;
        }

        var context = SpecificationContextFactory.For(specification, project: null);
        var assessment = await RunAgentAsync<SpecQualityAssessment>(specification, AgentIds.SpecQuality, context, QualityFormat, tools: null, cancellationToken);
        findings.AddRange(assessment.Issues.Select(issue =>
            new QualityFinding(QualityFindingSource.Agent, issue.Severity, issue.Message.Trim(), issue.Reference)));
        return findings;
    }

    /// <summary>
    /// O agente lê o repositório numa cópia própria, só com ferramentas de leitura. A cópia nunca recebe commit
    /// nem é enviada: a branch existe só porque o clone sempre cria uma.
    /// </summary>
    private async Task<T> RunWithRepositoryAsync<T>(
        Specification specification, string agentId, ChatResponseFormat format, CancellationToken cancellationToken)
    {
        var branch = $"spec/{specification.WorkItemKey}-{specification.Id.ToString("N")[^8..]}-r{(specification.CurrentRevision?.Number ?? 0) + 1}";
        var workspace = await workspaceManager.CreateAsync(specification.Repository, branch, cancellationToken);
        var project = await projectLoader.LoadAsync(workspace.RootPath, cancellationToken);

        // Sem comandos: o agente da spec lê, não executa nada.
        var tools = new WorkspaceTools(workspace, new Dictionary<string, string>(), commandRunner, workspaceManager, logger).ReadOnly();
        var context = SpecificationContextFactory.For(specification, project);
        return await RunAgentAsync<T>(specification, agentId, context, format, tools, cancellationToken);
    }

    private async Task<T> RunAgentAsync<T>(
        Specification specification,
        string agentId,
        SpecificationContext context,
        ChatResponseFormat format,
        IList<AITool>? tools,
        CancellationToken cancellationToken)
    {
        var agent = services.GetRequiredKeyedService<AIAgent>(agentId);
        var provider = services.GetRequiredKeyedService<AgentProviderInfo>(agentId);
        var input = JsonSerializer.Serialize(context, FeatureDeliveryJson.Options);

        var execution = Execution.Create(WorkflowName, $"{specification.WorkItemKey}: {agentId} ({specification.SourceTitle})", specification.WorkItemKey);
        execution.Start();
        var step = execution.StartAgent(agentId, provider, input);
        await executions.AddAsync(execution, CancellationToken.None);

        try
        {
            var chatOptions = new ChatOptions { ResponseFormat = format };
            if (tools is { Count: > 0 })
            {
                chatOptions.Tools = tools;
            }

            var response = await agent.RunAsync(input, options: new ChatClientAgentRunOptions(chatOptions), cancellationToken: cancellationToken);
            var output = StructuredOutput.FinalText(response);
            step.RecordResponse(output, FeatureDeliveryService.ToTokenUsage(response.Usage));
            var result = StructuredOutput.Read<T>(response, output, agentId);

            step.Complete();
            execution.Complete();
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            execution.Cancel();
            throw;
        }
        catch (Exception exception)
        {
            execution.Fail(exception.Message);
            throw;
        }
        finally
        {
            // A execução é gravada antes da spec: se a spec não puder ser salva, o consumo continua registrado.
            await executions.SaveChangesAsync(CancellationToken.None);
        }
    }
}

/// <param name="Specification">A spec depois da etapa, já gravada.</param>
/// <param name="Before">O estado em que ela estava antes.</param>
public sealed record SpecStageOutcome(Specification Specification, SpecificationStatus Before);
