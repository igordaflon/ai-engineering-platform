using System.ComponentModel;

namespace AIEngineeringPlatform.Core.FeatureDelivery;

[Description("Proposta de solução técnica.")]
public sealed record ArchitectureResult(
    string Summary,
    [property: Description("Abordagem arquitetural escolhida.")] string Approach,
    IReadOnlyList<ComponentDesign> Components,
    IReadOnlyList<ContractDesign> Contracts,
    [property: Description("Integrações necessárias com outros sistemas.")] IReadOnlyList<string> Integrations,
    IReadOnlyList<ArchitectureDecision> Decisions,
    IReadOnlyList<string> TechnicalImpacts,
    IReadOnlyList<string> Risks);

public sealed record ComponentDesign(
    string Name,
    string Responsibility,
    [property: Description("IDs dos requisitos atendidos pelo componente.")] IReadOnlyList<string> RequirementIds);

public sealed record ContractDesign(string Name, string Description);

public sealed record ArchitectureDecision(string Title, string Decision, string Rationale);
