using System.Globalization;
using System.Text;
using AIEngineeringPlatform.Core.FeatureDelivery;

namespace AIEngineeringPlatform.Core.Specifications;

/// <summary>
/// A spec em Markdown, para ficar no repositório ao lado do código que nasceu dela. O rodapé traz o hash e as
/// assinaturas: quem lê o PR sabe exatamente o que foi aprovado e por quem.
/// </summary>
public static class SpecMarkdown
{
    public static string Render(Specification specification, SpecRevision revision)
    {
        var document = revision.Document;
        var text = new StringBuilder();
        text.AppendLine($"# {specification.WorkItemKey}: {Inline(document.Title)}").AppendLine();
        text.AppendLine("> Spec aprovada na AI Engineering Platform. Este arquivo é gerado: alterações aqui não mudam o que foi assinado.").AppendLine();
        text.AppendLine($"- Card: [{specification.WorkItemKey}]({specification.WorkItemUrl})");
        text.AppendLine($"- Revisão: {revision.Number}");
        text.AppendLine($"- Criticidade: {specification.Criticality}");
        text.AppendLine($"- SHA-256: `{revision.ContentHash}`").AppendLine();

        text.AppendLine("## Resumo").AppendLine().AppendLine(Inline(document.Summary)).AppendLine();
        text.AppendLine("## Problema de negócio").AppendLine().AppendLine(Inline(document.BusinessProblem)).AppendLine();
        List(text, "Escopo", document.Scope);
        List(text, "Fora do escopo", document.OutOfScope);
        Items(text, "Requisitos funcionais", document.FunctionalRequirements);
        Items(text, "Requisitos não funcionais", document.NonFunctionalRequirements);
        Items(text, "Regras de negócio", document.BusinessRules);

        if (document.AcceptanceCriteria.Count > 0)
        {
            text.AppendLine("## Critérios de aceite").AppendLine();
            foreach (var criterion in document.AcceptanceCriteria)
            {
                var card = criterion.CardCriterion is { } number ? $"; critério {number} do card" : string.Empty;
                text.AppendLine($"- **{criterion.Id}** {Inline(criterion.Description)} _(verifica {string.Join(", ", criterion.RequirementIds)}{card})_");
            }

            text.AppendLine();
        }

        List(text, "Componentes afetados", document.AffectedComponents);
        List(text, "Restrições", document.Constraints);
        List(text, "Premissas", document.Assumptions);
        List(text, "Riscos", document.Risks);

        var answered = specification.Questions.Where(question => !question.IsOpen).OrderBy(question => question.CreatedAt).ToList();
        if (answered.Count > 0)
        {
            text.AppendLine("## Perguntas respondidas").AppendLine();
            foreach (var question in answered)
            {
                text.AppendLine($"- **{Inline(question.Text)}** {Inline(question.Answer!)} — {question.AnsweredByName}");
            }

            text.AppendLine();
        }

        text.AppendLine("## Assinaturas").AppendLine();
        text.AppendLine("| Papel | Pessoa | Data (UTC) | Comentário |").AppendLine("|---|---|---|---|");
        foreach (var approval in specification.Approvals.Where(approval => approval.IsValidFor(revision)).OrderBy(approval => approval.Role))
        {
            text.AppendLine($"| {approval.Role} | {Cell(approval.UserName)} | {approval.CreatedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} | {Cell(approval.Comment)} |");
        }

        return text.ToString().TrimEnd() + Environment.NewLine;
    }

    private static void List(StringBuilder text, string title, IReadOnlyList<string> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        text.AppendLine($"## {title}").AppendLine();
        foreach (var item in items)
        {
            text.AppendLine($"- {Inline(item)}");
        }

        text.AppendLine();
    }

    private static void Items(StringBuilder text, string title, IReadOnlyList<RequirementItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        text.AppendLine($"## {title}").AppendLine();
        foreach (var item in items)
        {
            text.AppendLine($"- **{item.Id}** {Inline(item.Description)}");
        }

        text.AppendLine();
    }

    private static string Inline(string value) => value.ReplaceLineEndings(" ").Trim();

    private static string Cell(string value) => Inline(value).Replace("|", "\\|", StringComparison.Ordinal);
}
