using System.Text.Json;
using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Agents.AI.Workflows;

namespace AIEngineeringPlatform.Agents.Workflows;

/// <summary>
/// Etapa da plataforma, sem modelo, no lugar do Requirements Agent: os requisitos vêm da spec aprovada. Um
/// modelo reinterpretando o que já foi assinado é exatamente o que o gate quer evitar.
/// </summary>
internal sealed class SpecificationExecutor(ApprovedSpecification spec)
    : Executor<FeatureDeliveryContext, FeatureDeliveryContext>(StepIds.Specification)
{
    public override async ValueTask<FeatureDeliveryContext> HandleAsync(
        FeatureDeliveryContext message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        var input = JsonSerializer.Serialize(
            new { spec.SpecificationId, spec.RevisionNumber, spec.ContentHash, spec.Criticality, spec.Signatures },
            FeatureDeliveryJson.Options);
        await context.AddEventAsync(new AgentStepStartedEvent(Id, agentId: null, input), cancellationToken);

        var requirements = spec.ToRequirements();
        await context.AddEventAsync(
            new AgentRespondedEvent(Id, JsonSerializer.Serialize(requirements, FeatureDeliveryJson.Options), usage: null),
            cancellationToken);

        return message with { Requirements = requirements };
    }
}
