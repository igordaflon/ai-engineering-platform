using System.ComponentModel;
using System.Text.Json.Serialization;
using AIEngineeringPlatform.Core.Specifications;

namespace AIEngineeringPlatform.Core.FeatureDelivery;

/// <summary>
/// Contexto compartilhado do workflow. É imutável: cada etapa devolve uma cópia acrescida do próprio
/// resultado, de modo que um agente recebe a demanda original e tudo o que foi produzido antes dele.
/// O projeto vem logo após a demanda: é a parte estável do prompt, a mesma em todas as etapas.
/// </summary>
public sealed record FeatureDeliveryContext(
    string OriginalRequest,
    ProjectContext? Project = null,
    [property: Description("Critérios de aceite da demanda. Com spec aprovada, são os critérios CA-xx dela. Definem quando a demanda está pronta.")]
    IReadOnlyList<string>? AcceptanceCriteria = null,
    [property: Description("Spec aprovada e assinada pelo time. É a fonte de verdade da demanda: escopo, requisitos e critérios não podem ser alterados.")]
    SpecDocument? ApprovedSpec = null,
    RequirementsResult? Requirements = null,
    ArchitectureResult? Architecture = null,
    ImplementationResult? Implementation = null,
    QaResult? Qa = null,
    VerificationResult? Verification = null,
    CodeReviewResult? Review = null,
    ImplementationResult? Correction = null,
    CodeReviewResult? FinalReview = null)
{
    /// <summary>A revisão que vale: a da rodada de correção, quando houve, ou a primeira.</summary>
    [JsonIgnore]
    public CodeReviewResult? EffectiveReview => FinalReview ?? Review;
}
