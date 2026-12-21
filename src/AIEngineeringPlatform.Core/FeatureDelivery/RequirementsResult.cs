using System.ComponentModel;

namespace AIEngineeringPlatform.Core.FeatureDelivery;

[Description("Especificação estruturada da demanda.")]
public sealed record RequirementsResult(
    [property: Description("Resumo da demanda em uma ou duas frases.")] string Summary,
    [property: Description("Problema de negócio que a demanda resolve.")] string BusinessProblem,
    [property: Description("Requisitos funcionais, com IDs RF-01, RF-02...")] IReadOnlyList<RequirementItem> FunctionalRequirements,
    [property: Description("Requisitos não funcionais, com IDs RNF-01, RNF-02...")] IReadOnlyList<RequirementItem> NonFunctionalRequirements,
    [property: Description("Regras de negócio, com IDs RN-01, RN-02...")] IReadOnlyList<RequirementItem> BusinessRules,
    IReadOnlyList<string> Constraints,
    IReadOnlyList<string> Assumptions,
    [property: Description("Pontos ambíguos, escritos como perguntas ao solicitante.")] IReadOnlyList<string> Ambiguities,
    IReadOnlyList<string> Risks);

public sealed record RequirementItem(
    [property: Description("Identificador único, citado pelas etapas seguintes.")] string Id,
    string Description);
