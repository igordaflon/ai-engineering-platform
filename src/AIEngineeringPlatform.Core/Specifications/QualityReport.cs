using System.ComponentModel;
using System.Text.Json;
using AIEngineeringPlatform.Core.FeatureDelivery;

namespace AIEngineeringPlatform.Core.Specifications;

/// <summary>Resultado das verificações de qualidade de uma revisão.</summary>
public sealed class QualityReport
{
    private QualityReport()
    {
    }

    public Guid Id { get; private set; }

    public Guid SpecificationId { get; private set; }

    public int RevisionNumber { get; private set; }

    /// <summary>Rodada do quality na spec, a partir de 1. Volta a 1 quando uma pessoa intervém.</summary>
    public int Round { get; private set; }

    public bool Passed { get; private set; }

    /// <summary>Os achados em JSON.</summary>
    public string FindingsJson { get; private set; } = "[]";

    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyList<QualityFinding> Findings =>
        JsonSerializer.Deserialize<List<QualityFinding>>(FindingsJson, FeatureDeliveryJson.Options) ?? [];

    internal static QualityReport Create(Guid specificationId, int revisionNumber, int round, IReadOnlyList<QualityFinding> findings) => new()
    {
        Id = Guid.CreateVersion7(),
        SpecificationId = specificationId,
        RevisionNumber = revisionNumber,
        Round = round,
        Passed = findings.All(finding => finding.Severity != QualityFindingSeverity.Blocking),
        FindingsJson = JsonSerializer.Serialize(findings, FeatureDeliveryJson.Options),
        CreatedAt = DateTimeOffset.UtcNow,
    };
}

public sealed record QualityFinding(
    QualityFindingSource Source,
    [property: Description("Blocking impede a aprovação; Advisory é só recomendação.")] QualityFindingSeverity Severity,
    [property: Description("O problema e, quando houver, o trecho ou ID afetado.")] string Message,
    [property: Description("ID do requisito ou critério afetado, como RF-02. Nulo quando o achado é geral.")] string? Reference = null);
