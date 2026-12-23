using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Specifications;
using static AIEngineeringPlatform.Tests.Specifications.SpecFixtures;

namespace AIEngineeringPlatform.Tests.Specifications;

public sealed class SpecQualityRulesTests
{
    private static readonly IReadOnlyList<string> CardCriteria = ["Exporta os pedidos do mês selecionado"];

    [Fact]
    public void Complete_spec_has_no_findings()
    {
        Assert.Empty(Evaluate(Document()));
    }

    [Fact]
    public void Open_questions_block()
    {
        var findings = SpecQualityRules.Evaluate(Document(), CardCriteria, "Justificativa.", openQuestions: 2);

        Assert.Contains(findings, finding => finding.Message.Contains("2 pergunta", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_card_criterion_must_be_covered()
    {
        var document = Document() with
        {
            AcceptanceCriteria = [new SpecAcceptanceCriterion("CA-01", "Exporta CSV.", ["RF-01"])],
        };

        var finding = Assert.Single(Evaluate(document));

        Assert.Contains("critério 1 do card", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Criteria_must_reference_existing_requirements_and_every_functional_requirement_must_be_verified()
    {
        var document = Document() with
        {
            FunctionalRequirements =
            [
                new RequirementItem("RF-01", "Exportar."),
                new RequirementItem("RF-02", "Enviar por e-mail."),
            ],
            AcceptanceCriteria = [new SpecAcceptanceCriterion("CA-01", "Exporta CSV.", ["RF-01", "RF-09"], 1)],
        };

        var findings = Evaluate(document);

        Assert.Contains(findings, finding => finding.Reference == "CA-01" && finding.Message.Contains("RF-09", StringComparison.Ordinal));
        Assert.Contains(findings, finding => finding.Reference == "RF-02");
    }

    [Theory]
    [InlineData("Formato do arquivo: TBD")]
    [InlineData("Separador a definir com o financeiro")]
    [InlineData("Limite de linhas ???")]
    public void Placeholders_block(string text)
    {
        var document = Document() with { Assumptions = [text] };

        var finding = Assert.Single(Evaluate(document));

        Assert.Contains("premissas", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Ids_must_follow_the_pattern_and_be_unique()
    {
        var document = Document() with
        {
            BusinessRules = [new RequirementItem("RF-01", "Duplicado e fora do padrão.")],
        };

        var findings = Evaluate(document);

        Assert.Contains(findings, finding => finding.Message.Contains("RN-01", StringComparison.Ordinal));
        Assert.Contains(findings, finding => finding.Message.Contains("mais de uma vez", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_justification_blocks()
    {
        var findings = SpecQualityRules.Evaluate(Document(), CardCriteria, " ", 0);

        Assert.Single(findings);
    }

    private static IReadOnlyList<QualityFinding> Evaluate(SpecDocument document) =>
        SpecQualityRules.Evaluate(document, CardCriteria, "Mudança só de leitura.", 0);
}
