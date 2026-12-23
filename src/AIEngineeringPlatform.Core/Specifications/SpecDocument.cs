using System.ComponentModel;
using AIEngineeringPlatform.Core.FeatureDelivery;

namespace AIEngineeringPlatform.Core.Specifications;

/// <summary>
/// Conteúdo da spec: o que é assinado e o que o workflow de desenvolvimento recebe. Os IDs seguem o
/// padrão dos requisitos (RF-01, RNF-01, RN-01) e dos critérios de aceite (CA-01).
/// </summary>
[Description("Especificação da demanda, para ser aprovada por pessoas antes do desenvolvimento.")]
public sealed record SpecDocument(
    [property: Description("Título curto da demanda.")] string Title,
    [property: Description("Resumo da demanda em uma ou duas frases.")] string Summary,
    [property: Description("Problema de negócio que a demanda resolve.")] string BusinessProblem,
    [property: Description("O que está dentro do escopo.")] IReadOnlyList<string> Scope,
    [property: Description("O que fica explicitamente fora do escopo.")] IReadOnlyList<string> OutOfScope,
    [property: Description("Requisitos funcionais, com IDs RF-01, RF-02...")] IReadOnlyList<RequirementItem> FunctionalRequirements,
    [property: Description("Requisitos não funcionais, com IDs RNF-01, RNF-02...")] IReadOnlyList<RequirementItem> NonFunctionalRequirements,
    [property: Description("Regras de negócio, com IDs RN-01, RN-02...")] IReadOnlyList<RequirementItem> BusinessRules,
    [property: Description("Critérios de aceite verificáveis, com IDs CA-01, CA-02...")] IReadOnlyList<SpecAcceptanceCriterion> AcceptanceCriteria,
    [property: Description("Partes do sistema que a demanda altera, como módulos, componentes, APIs e tabelas.")] IReadOnlyList<string> AffectedComponents,
    IReadOnlyList<string> Constraints,
    IReadOnlyList<string> Assumptions,
    IReadOnlyList<string> Risks)
{
    /// <summary>Todos os requisitos e regras, na ordem do documento.</summary>
    public IEnumerable<RequirementItem> AllRequirements =>
        FunctionalRequirements.Concat(NonFunctionalRequirements).Concat(BusinessRules);
}

public sealed record SpecAcceptanceCriterion(
    [property: Description("Identificador único, como CA-01.")] string Id,
    [property: Description("Critério verificável, de preferência no formato dado/quando/então.")] string Description,
    [property: Description("IDs dos requisitos e regras que este critério verifica, como RF-01.")] IReadOnlyList<string> RequirementIds,
    [property: Description("Número (a partir de 1) do critério de aceite do card que este critério detalha. Nulo quando não vem do card.")] int? CardCriterion = null);

/// <summary>O que um agente produz ao gerar ou revisar a spec.</summary>
[Description("Versão da spec produzida pelo agente, com as perguntas que só uma pessoa pode responder.")]
public sealed record SpecDraft(
    SpecDocument Document,
    [property: Description("Criticidade sugerida: Low, Medium ou High.")] Criticality SuggestedCriticality,
    [property: Description("Por que essa criticidade: dados, segurança, integrações, migrações, alcance da mudança.")] string CriticalityJustification,
    [property: Description("Perguntas ao solicitante sobre o que não pode ser deduzido do card nem do repositório. Vazia quando não há dúvidas.")] IReadOnlyList<string> Questions);
