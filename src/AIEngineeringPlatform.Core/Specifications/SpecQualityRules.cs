using System.Text.RegularExpressions;
using AIEngineeringPlatform.Core.FeatureDelivery;

namespace AIEngineeringPlatform.Core.Specifications;

/// <summary>
/// Verificações fixas do quality, sem modelo: o mínimo que uma spec precisa cumprir para ser assinada, seja
/// qual for a opinião do agente. Todo achado aqui é bloqueante.
/// </summary>
public static partial class SpecQualityRules
{
    public static IReadOnlyList<QualityFinding> Evaluate(Specification specification)
    {
        var revision = specification.CurrentRevision
            ?? throw new SpecificationRuleException("A spec ainda não tem conteúdo.");
        return Evaluate(
            revision.Document,
            specification.SourceAcceptanceCriteria,
            specification.CriticalityJustification,
            specification.OpenQuestions.Count());
    }

    public static IReadOnlyList<QualityFinding> Evaluate(
        SpecDocument document, IReadOnlyList<string> cardCriteria, string? criticalityJustification, int openQuestions)
    {
        var findings = new List<QualityFinding>();

        void Fail(string message, string? reference = null) =>
            findings.Add(new QualityFinding(QualityFindingSource.Rule, QualityFindingSeverity.Blocking, message, reference));

        if (openQuestions > 0)
        {
            Fail($"Há {openQuestions} pergunta(s) sem resposta.");
        }

        if (string.IsNullOrWhiteSpace(document.Title) || string.IsNullOrWhiteSpace(document.Summary))
        {
            Fail("A spec precisa de título e resumo.");
        }

        if (document.Scope.Count == 0)
        {
            Fail("O escopo está vazio.");
        }

        if (document.FunctionalRequirements.Count == 0)
        {
            Fail("Não há requisitos funcionais.");
        }

        if (document.AcceptanceCriteria.Count == 0)
        {
            Fail("Não há critérios de aceite.");
        }

        if (string.IsNullOrWhiteSpace(criticalityJustification))
        {
            Fail("A criticidade não tem justificativa.");
        }

        CheckIds(document.FunctionalRequirements, FunctionalId(), "RF-01", Fail);
        CheckIds(document.NonFunctionalRequirements, NonFunctionalId(), "RNF-01", Fail);
        CheckIds(document.BusinessRules, BusinessRuleId(), "RN-01", Fail);

        var requirementIds = document.AllRequirements.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var duplicated = document.AllRequirements.Select(item => item.Id)
            .Concat(document.AcceptanceCriteria.Select(item => item.Id))
            .GroupBy(id => id, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key);
        foreach (var id in duplicated)
        {
            Fail($"O ID {id} aparece mais de uma vez.", id);
        }

        var verified = new HashSet<string>(StringComparer.Ordinal);
        foreach (var criterion in document.AcceptanceCriteria)
        {
            if (!CriterionId().IsMatch(criterion.Id))
            {
                Fail($"O critério \"{criterion.Id}\" não segue o padrão CA-01.", criterion.Id);
            }

            if (string.IsNullOrWhiteSpace(criterion.Description))
            {
                Fail($"O critério {criterion.Id} está vazio.", criterion.Id);
            }

            if (criterion.RequirementIds.Count == 0)
            {
                Fail($"O critério {criterion.Id} não verifica nenhum requisito.", criterion.Id);
            }

            foreach (var id in criterion.RequirementIds)
            {
                if (requirementIds.Contains(id))
                {
                    verified.Add(id);
                }
                else
                {
                    Fail($"O critério {criterion.Id} cita {id}, que não existe na spec.", criterion.Id);
                }
            }

            if (criterion.CardCriterion is { } number && (number < 1 || number > cardCriteria.Count))
            {
                Fail($"O critério {criterion.Id} aponta para o critério {number} do card, que não existe.", criterion.Id);
            }
        }

        foreach (var requirement in document.FunctionalRequirements.Where(item => !verified.Contains(item.Id)))
        {
            Fail($"O requisito {requirement.Id} não é verificado por nenhum critério de aceite.", requirement.Id);
        }

        for (var number = 1; number <= cardCriteria.Count; number++)
        {
            if (!document.AcceptanceCriteria.Any(criterion => criterion.CardCriterion == number))
            {
                Fail($"O critério {number} do card não é coberto por nenhum critério da spec: \"{cardCriteria[number - 1]}\".");
            }
        }

        foreach (var (where, text) in Texts(document))
        {
            if (Placeholder().Match(text) is { Success: true } match)
            {
                Fail($"Trecho pendente (\"{match.Value}\") em {where}.");
            }
        }

        return findings;
    }

    private static void CheckIds(IReadOnlyList<RequirementItem> items, Regex pattern, string example, Action<string, string?> fail)
    {
        foreach (var item in items)
        {
            if (!pattern.IsMatch(item.Id))
            {
                fail($"O ID \"{item.Id}\" não segue o padrão {example}.", item.Id);
            }

            if (string.IsNullOrWhiteSpace(item.Description))
            {
                fail($"O item {item.Id} está vazio.", item.Id);
            }
        }
    }

    private static IEnumerable<(string Where, string Text)> Texts(SpecDocument document)
    {
        yield return ("título", document.Title);
        yield return ("resumo", document.Summary);
        yield return ("problema de negócio", document.BusinessProblem);
        foreach (var item in document.Scope) yield return ("escopo", item);
        foreach (var item in document.OutOfScope) yield return ("fora do escopo", item);
        foreach (var item in document.AllRequirements) yield return (item.Id, item.Description);
        foreach (var item in document.AcceptanceCriteria) yield return (item.Id, item.Description);
        foreach (var item in document.AffectedComponents) yield return ("componentes afetados", item);
        foreach (var item in document.Constraints) yield return ("restrições", item);
        foreach (var item in document.Assumptions) yield return ("premissas", item);
        foreach (var item in document.Risks) yield return ("riscos", item);
    }

    [GeneratedRegex(@"^RF-\d{2,}$")]
    private static partial Regex FunctionalId();

    [GeneratedRegex(@"^RNF-\d{2,}$")]
    private static partial Regex NonFunctionalId();

    [GeneratedRegex(@"^RN-\d{2,}$")]
    private static partial Regex BusinessRuleId();

    [GeneratedRegex(@"^CA-\d{2,}$")]
    private static partial Regex CriterionId();

    [GeneratedRegex(@"\bTBD\b|\bTODO\b|\bFIXME\b|\ba definir\b|\?{3,}|\[[^\]]*definir[^\]]*\]|<[^>]*preencher[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Placeholder();
}
