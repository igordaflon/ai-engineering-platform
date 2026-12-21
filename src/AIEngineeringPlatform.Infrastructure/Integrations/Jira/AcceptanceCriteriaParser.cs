using System.Text.RegularExpressions;

namespace AIEngineeringPlatform.Infrastructure.Integrations.Jira;

/// <summary>
/// Encontra os critérios de aceite na descrição do card (já convertida pelo <see cref="AdfConverter"/>).
/// A seção começa num título ou linha "Critérios de aceite" (ou "Critérios de aceitação",
/// "Acceptance criteria") e termina no próximo título do mesmo nível ou acima.
/// Cada item de lista é um critério; sem lista, cada parágrafo é um critério (útil para Dado/Quando/Então).
/// </summary>
internal static partial class AcceptanceCriteriaParser
{
    public static IReadOnlyList<string> Extract(string description)
    {
        var criteria = new List<string>();
        var paragraph = new List<string>();
        int? sectionLevel = null;
        var sawListItem = false;

        foreach (var rawLine in description.Replace("\r", string.Empty).Split('\n'))
        {
            var line = rawLine.TrimEnd();
            var trimmed = line.Trim();
            var headingLevel = HeadingLevel(trimmed);

            if (sectionLevel is null)
            {
                if (SectionTitle().IsMatch(Label(trimmed)))
                {
                    sectionLevel = headingLevel;
                }

                continue;
            }

            // Um título do mesmo nível ou acima encerra a seção. Se a seção começou num parágrafo, qualquer título a encerra.
            if (headingLevel > 0 && (sectionLevel == 0 || headingLevel <= sectionLevel))
            {
                break;
            }

            if (trimmed.Length == 0 || headingLevel > 0)
            {
                FlushParagraph(paragraph, criteria);
                continue;
            }

            var item = ListItem().Match(trimmed);
            if (item.Success)
            {
                FlushParagraph(paragraph, criteria);
                var text = item.Groups["text"].Value.Trim();
                var isNested = line.Length - line.TrimStart().Length >= 2;
                if (isNested && sawListItem && criteria.Count > 0)
                {
                    criteria[^1] = $"{criteria[^1]} — {text}";
                }
                else if (text.Length > 0)
                {
                    criteria.Add(text);
                }

                sawListItem = true;
                continue;
            }

            // Depois de uma lista, um parágrafo comum é outro assunto: a seção acabou.
            if (sawListItem)
            {
                break;
            }

            paragraph.Add(trimmed);
        }

        FlushParagraph(paragraph, criteria);
        return criteria;
    }

    private static void FlushParagraph(List<string> paragraph, List<string> criteria)
    {
        if (paragraph.Count > 0)
        {
            criteria.Add(string.Join(' ', paragraph));
            paragraph.Clear();
        }
    }

    private static int HeadingLevel(string line)
    {
        var level = line.TakeWhile(character => character == '#').Count();
        return level is > 0 and <= 6 && line.Length > level && line[level] == ' ' ? level : 0;
    }

    /// <summary>A linha sem marcação de título, negrito e dois-pontos finais.</summary>
    private static string Label(string line) => line.TrimStart('#').Trim().Trim('*', '_').TrimEnd(':').Trim().Trim('*', '_').Trim();

    [GeneratedRegex(@"^(crit[eé]rios?\s+de\s+(aceite|aceita[cç][aã]o)|acceptance\s+criteria)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SectionTitle();

    [GeneratedRegex(@"^(?:[-*+]|\d+[.)])\s+(?:\[[ xX]\]\s*)?(?<text>.*)$")]
    private static partial Regex ListItem();
}
