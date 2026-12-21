using System.ComponentModel;

namespace AIEngineeringPlatform.Core.FeatureDelivery;

[Description("Revisão técnica da solução, considerando todas as etapas anteriores.")]
public sealed record CodeReviewResult(
    string Summary,
    ReviewVerdict Verdict,
    IReadOnlyList<string> Strengths,
    IReadOnlyList<ReviewFinding> Findings,
    IReadOnlyList<string> TechnicalRisks);

public enum ReviewVerdict
{
    Approved,
    ApprovedWithRemarks,
    ChangesRequired,
}

public enum FindingSeverity
{
    Low,
    Medium,
    High,
    Critical,
}

public sealed record ReviewFinding(
    [property: Description("Identificador do achado: CR-01, CR-02...")] string Id,
    FindingSeverity Severity,
    [property: Description("Categoria: requisitos, arquitetura, segurança, manutenção...")] string Category,
    string Description,
    [property: Description("Por que o ponto importa.")] string Justification,
    string Recommendation);
