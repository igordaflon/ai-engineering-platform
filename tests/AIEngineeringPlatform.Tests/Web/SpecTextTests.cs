using AIEngineeringPlatform.Web.Specs;
using static AIEngineeringPlatform.Tests.Specifications.SpecFixtures;

namespace AIEngineeringPlatform.Tests.Web;

public sealed class SpecTextTests
{
    [Fact]
    public void Text_round_trips_the_document()
    {
        var document = Document() with
        {
            AcceptanceCriteria =
            [
                new("CA-01", "Dado um pedido, quando exportar, então o CSV traz o pedido.", ["RF-01", "RN-01"], 1),
                new("CA-02", "Sem referência e sem card.", []),
            ],
        };

        var text = SpecText.Render(document);
        var (parsed, errors) = SpecText.Parse(text);

        Assert.Empty(errors);
        Assert.NotNull(parsed);
        Assert.Equal(text, SpecText.Render(parsed));
        Assert.Equal(document.Title, parsed.Title);
        Assert.Equal(["RF-01", "RN-01"], parsed.AcceptanceCriteria[0].RequirementIds);
        Assert.Equal(1, parsed.AcceptanceCriteria[0].CardCriterion);
        Assert.Null(parsed.AcceptanceCriteria[1].CardCriterion);
        Assert.Equal(document.FunctionalRequirements.Select(item => item.Id), parsed.FunctionalRequirements.Select(item => item.Id));
    }

    [Fact]
    public void Format_errors_point_to_the_line()
    {
        var (document, errors) = SpecText.Parse("# Título\nExportar\n# Requisitos funcionais\nRF-01 sem traço\n- RF-02 sem dois pontos\n# Seção nova\n");

        Assert.Null(document);
        Assert.Contains(errors, error => error.StartsWith("Linha 4:", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.StartsWith("Linha 5:", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.StartsWith("Linha 6:", StringComparison.Ordinal) && error.Contains("Seção nova"));
    }

    [Fact]
    public void Line_breaks_inside_an_item_do_not_create_new_items()
    {
        var document = Document() with { Risks = ["Primeira linha\nsegunda linha"] };

        var (parsed, errors) = SpecText.Parse(SpecText.Render(document));

        Assert.Empty(errors);
        Assert.Equal(["Primeira linha segunda linha"], parsed!.Risks);
    }

    [Fact]
    public void Diff_marks_only_what_changed()
    {
        var diff = LineDiff.Compare("a\nb\nc\n", "a\nx\nc\nd\n");

        Assert.Equal(
            [(DiffKind.Same, "a"), (DiffKind.Removed, "b"), (DiffKind.Added, "x"), (DiffKind.Same, "c"), (DiffKind.Added, "d")],
            diff.Select(line => (line.Kind, line.Text)));
    }
}
