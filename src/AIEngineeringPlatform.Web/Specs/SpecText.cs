using System.Text;
using System.Text.RegularExpressions;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Specifications;

namespace AIEngineeringPlatform.Web.Specs;

/// <summary>
/// A spec como texto: uma seção por campo, um item por linha. É o formato da edição no painel e da comparação
/// entre revisões, para que a diferença mostrada seja exatamente o que uma pessoa editaria.
/// </summary>
internal static partial class SpecText
{
    private sealed record Section(string Heading, bool IsList);

    private static readonly Section Title = new("Título", false);
    private static readonly Section Summary = new("Resumo", false);
    private static readonly Section Problem = new("Problema de negócio", false);
    private static readonly Section Scope = new("Escopo", true);
    private static readonly Section OutOfScope = new("Fora do escopo", true);
    private static readonly Section Functional = new("Requisitos funcionais", true);
    private static readonly Section NonFunctional = new("Requisitos não funcionais", true);
    private static readonly Section Rules = new("Regras de negócio", true);
    private static readonly Section Criteria = new("Critérios de aceite", true);
    private static readonly Section Components = new("Componentes afetados", true);
    private static readonly Section Constraints = new("Restrições", true);
    private static readonly Section Assumptions = new("Premissas", true);
    private static readonly Section Risks = new("Riscos", true);

    private static readonly Section[] Sections =
        [Title, Summary, Problem, Scope, OutOfScope, Functional, NonFunctional, Rules, Criteria, Components, Constraints, Assumptions, Risks];

    public static string Render(SpecDocument document)
    {
        var text = new StringBuilder();
        Write(text, Title, [document.Title]);
        Write(text, Summary, [document.Summary]);
        Write(text, Problem, [document.BusinessProblem]);
        Write(text, Scope, document.Scope);
        Write(text, OutOfScope, document.OutOfScope);
        Write(text, Functional, document.FunctionalRequirements.Select(Requirement));
        Write(text, NonFunctional, document.NonFunctionalRequirements.Select(Requirement));
        Write(text, Rules, document.BusinessRules.Select(Requirement));
        Write(text, Criteria, document.AcceptanceCriteria.Select(Criterion));
        Write(text, Components, document.AffectedComponents);
        Write(text, Constraints, document.Constraints);
        Write(text, Assumptions, document.Assumptions);
        Write(text, Risks, document.Risks);
        return text.ToString().TrimEnd() + "\n";
    }

    /// <summary>O formato de cada linha de critério de aceite, para a ajuda do editor.</summary>
    public const string CriterionFormat = "- CA-01 [RF-01, RN-02] (card 1): dado..., quando..., então...";

    /// <returns>O documento, ou os erros de formato com o número da linha.</returns>
    public static (SpecDocument? Document, IReadOnlyList<string> Errors) Parse(string text)
    {
        var errors = new List<string>();
        var content = Sections.ToDictionary(section => section, _ => new List<(int Line, string Text)>());
        Section? current = null;
        var lines = text.Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            var number = i + 1;
            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                var heading = line[2..].Trim();
                current = Sections.FirstOrDefault(section => string.Equals(section.Heading, heading, StringComparison.OrdinalIgnoreCase));
                if (current is null)
                {
                    errors.Add($"Linha {number}: a seção \"{heading}\" não existe. Use: {string.Join(", ", Sections.Select(section => section.Heading))}.");
                }

                continue;
            }

            if (string.IsNullOrWhiteSpace(line) || current is null)
            {
                if (current is null && !string.IsNullOrWhiteSpace(line))
                {
                    errors.Add($"Linha {number}: texto fora de uma seção. Comece com \"# Título\".");
                }

                continue;
            }

            if (current.IsList)
            {
                if (!line.StartsWith("- ", StringComparison.Ordinal))
                {
                    errors.Add($"Linha {number}: em \"{current.Heading}\", cada item começa com \"- \".");
                    continue;
                }

                content[current].Add((number, line[2..].Trim()));
            }
            else
            {
                content[current].Add((number, line.Trim()));
            }
        }

        string Paragraph(Section section) => string.Join("\n", content[section].Select(item => item.Text));
        List<string> Items(Section section) => content[section].Select(item => item.Text).ToList();
        List<RequirementItem> Requirements(Section section) => content[section]
            .Select(item => ParseRequirement(item.Line, item.Text, section.Heading, errors))
            .OfType<RequirementItem>()
            .ToList();

        // Tudo é lido antes de conferir os erros, para a pessoa ver todos os problemas de uma vez.
        var functional = Requirements(Functional);
        var nonFunctional = Requirements(NonFunctional);
        var rules = Requirements(Rules);
        var criteria = content[Criteria]
            .Select(item => ParseCriterion(item.Line, item.Text, errors))
            .OfType<SpecAcceptanceCriterion>()
            .ToList();

        if (Paragraph(Title).Contains('\n'))
        {
            errors.Add("O título deve ter uma linha só.");
        }

        if (errors.Count > 0)
        {
            return (null, errors);
        }

        return (new SpecDocument(
            Paragraph(Title),
            Paragraph(Summary),
            Paragraph(Problem),
            Items(Scope),
            Items(OutOfScope),
            functional,
            nonFunctional,
            rules,
            criteria,
            Items(Components),
            Items(Constraints),
            Items(Assumptions),
            Items(Risks)), []);
    }

    private static void Write(StringBuilder text, Section section, IEnumerable<string> lines)
    {
        text.Append("# ").Append(section.Heading).Append('\n');
        foreach (var line in lines)
        {
            // Quebras de linha dentro de um item virariam itens novos na volta.
            var single = section.IsList ? line.ReplaceLineEndings(" ") : line;
            text.Append(section.IsList ? "- " : "").Append(single).Append('\n');
        }

        text.Append('\n');
    }

    private static string Requirement(RequirementItem item) => $"{item.Id}: {item.Description}";

    private static string Criterion(SpecAcceptanceCriterion criterion)
    {
        var text = new StringBuilder(criterion.Id);
        if (criterion.RequirementIds.Count > 0)
        {
            text.Append(" [").Append(string.Join(", ", criterion.RequirementIds)).Append(']');
        }

        if (criterion.CardCriterion is { } card)
        {
            text.Append(" (card ").Append(card).Append(')');
        }

        return text.Append(": ").Append(criterion.Description).ToString();
    }

    private static RequirementItem? ParseRequirement(int line, string text, string heading, List<string> errors)
    {
        var match = RequirementPattern().Match(text);
        if (!match.Success)
        {
            errors.Add($"Linha {line}: em \"{heading}\", use \"- ID: descrição\", como \"- RF-01: ...\".");
            return null;
        }

        return new RequirementItem(match.Groups["id"].Value, match.Groups["text"].Value.Trim());
    }

    private static SpecAcceptanceCriterion? ParseCriterion(int line, string text, List<string> errors)
    {
        var match = CriterionPattern().Match(text);
        if (!match.Success)
        {
            errors.Add($"Linha {line}: critério fora do formato \"{CriterionFormat}\". Os colchetes e o (card N) são opcionais.");
            return null;
        }

        var requirements = match.Groups["refs"].Success
            ? match.Groups["refs"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
            : [];
        int? card = match.Groups["card"].Success ? int.Parse(match.Groups["card"].Value, System.Globalization.CultureInfo.InvariantCulture) : null;
        return new SpecAcceptanceCriterion(match.Groups["id"].Value, match.Groups["text"].Value.Trim(), requirements, card);
    }

    [GeneratedRegex(@"^(?<id>[A-Za-z]+-\d+)\s*:\s*(?<text>.+)$")]
    private static partial Regex RequirementPattern();

    [GeneratedRegex(@"^(?<id>[A-Za-z]+-\d+)\s*(\[(?<refs>[^\]]*)\])?\s*(\(card\s+(?<card>\d{1,3})\))?\s*:\s*(?<text>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex CriterionPattern();
}
