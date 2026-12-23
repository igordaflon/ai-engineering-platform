using System.Text;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Workspaces;

namespace AIEngineeringPlatform.Agents.Workflows;

/// <summary>
/// Título e descrição do pull request, em Markdown, a partir do contexto final do workflow. A descrição é
/// o resumo para a revisão humana: requisitos, critérios de aceite, arquivos, testes, verificação e achados.
/// </summary>
internal static class PullRequestDescription
{
    /// <summary>O GitHub aceita até 65.536 caracteres; a folga cobre o aviso de corte.</summary>
    private const int MaxBodyChars = 60_000;

    private const int MaxTitleChars = 120;

    public static string Title(FeatureDeliveryRequest request, FeatureDeliveryContext context)
    {
        var title = request.WorkItem is { } item
            ? $"{item.Key}: {item.Title}"
            : context.Requirements?.Summary ?? context.OriginalRequest;
        title = title.ReplaceLineEndings(" ").Trim();
        return title.Length <= MaxTitleChars ? title : title[..(MaxTitleChars - 3)].TrimEnd() + "...";
    }

    public static string Body(Execution execution, FeatureDeliveryRequest request, FeatureDeliveryContext context, bool isDraft)
    {
        var body = new StringBuilder();
        var review = context.EffectiveReview;

        if (execution.IsSimulated)
        {
            body.AppendLine("> [!WARNING]")
                .AppendLine("> Execução em **modo de simulação**: as respostas dos agentes foram geradas localmente, sem IA.")
                .AppendLine();
        }

        if (isDraft)
        {
            body.AppendLine("> [!IMPORTANT]")
                .AppendLine("> Aberto como **rascunho**: a revisão da squad terminou com o parecer **Requer ajustes**. Veja os achados abaixo.")
                .AppendLine();
        }

        AppendDemand(body, request, context);
        AppendApprovedSpec(body, request);
        AppendRequirements(body, context.Requirements);
        AppendAcceptanceCriteria(body, context.AcceptanceCriteria);
        AppendChangedFiles(body, context);
        AppendTests(body, context.Qa);
        AppendVerification(body, context.Verification);
        AppendReview(body, review);

        body.AppendLine("---")
            .AppendLine($"Gerado pela AI Engineering Platform · execução `{execution.Id}` · workflow {execution.WorkflowName}");

        return Limit(body.ToString());
    }

    private static void AppendDemand(StringBuilder body, FeatureDeliveryRequest request, FeatureDeliveryContext context)
    {
        body.AppendLine("## Demanda");
        if (request.WorkItem is { } item)
        {
            body.AppendLine($"Card: [{item.Key}]({item.Url}) · {Inline(item.Title)}").AppendLine();
        }

        if (context.Requirements is { } requirements)
        {
            body.AppendLine(Inline(requirements.Summary)).AppendLine();
            body.AppendLine($"**Problema de negócio:** {Inline(requirements.BusinessProblem)}").AppendLine();
        }
        else
        {
            body.AppendLine(Inline(context.OriginalRequest)).AppendLine();
        }
    }

    /// <summary>De onde o código nasceu: a revisão assinada, o hash e quem assinou. A spec completa está na branch.</summary>
    private static void AppendApprovedSpec(StringBuilder body, FeatureDeliveryRequest request)
    {
        if (request.Spec is not { } spec)
        {
            return;
        }

        body.AppendLine("## Spec aprovada");
        if (request.WorkItem is { } card)
        {
            body.AppendLine($"Arquivo: `{spec.FilePath(card.Key)}` · revisão {spec.RevisionNumber} · criticidade {spec.Criticality}").AppendLine();
        }

        body.AppendLine($"SHA-256: `{spec.ContentHash}`").AppendLine();
        body.AppendLine("| Papel | Assinado por | Data (UTC) |").AppendLine("|---|---|---|");
        foreach (var signature in spec.Signatures)
        {
            body.AppendLine($"| {signature.Role} | {Inline(signature.UserName).Replace("|", "\\|", StringComparison.Ordinal)} | {signature.SignedAt.UtcDateTime:yyyy-MM-dd HH:mm} |");
        }

        body.AppendLine();
    }

    private static void AppendRequirements(StringBuilder body, RequirementsResult? requirements)
    {
        if (requirements is null)
        {
            return;
        }

        var items = requirements.FunctionalRequirements
            .Concat(requirements.NonFunctionalRequirements)
            .Concat(requirements.BusinessRules)
            .ToList();
        if (items.Count == 0)
        {
            return;
        }

        body.AppendLine("## Requisitos");
        foreach (var item in items)
        {
            body.AppendLine($"- **{Inline(item.Id)}** {Inline(item.Description)}");
        }

        body.AppendLine();
        if (requirements.Ambiguities.Count > 0)
        {
            body.AppendLine("<details><summary>Pontos em aberto levantados pela squad</summary>").AppendLine();
            foreach (var ambiguity in requirements.Ambiguities)
            {
                body.AppendLine($"- {Inline(ambiguity)}");
            }

            body.AppendLine().AppendLine("</details>").AppendLine();
        }
    }

    /// <summary>Em caixas de seleção, para quem valida marcar cada critério.</summary>
    private static void AppendAcceptanceCriteria(StringBuilder body, IReadOnlyList<string>? criteria)
    {
        if (criteria is not { Count: > 0 })
        {
            return;
        }

        body.AppendLine("## Critérios de aceite");
        foreach (var criterion in criteria)
        {
            body.AppendLine($"- [ ] {Inline(criterion)}");
        }

        body.AppendLine();
    }

    /// <summary>
    /// A lista real vem da verificação da plataforma; a descrição de cada arquivo, do que os agentes declararam.
    /// </summary>
    private static void AppendChangedFiles(StringBuilder body, FeatureDeliveryContext context)
    {
        var descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in (context.Implementation?.ChangedFiles ?? []).Concat(context.Correction?.ChangedFiles ?? []))
        {
            descriptions[NormalizePath(file.Path)] = file.Description;
        }

        var testFiles = new HashSet<string>((context.Qa?.TestFiles ?? []).Select(NormalizePath), StringComparer.OrdinalIgnoreCase);
        var files = context.Verification?.ChangedFiles
            ?? (context.Correction?.ChangedFiles ?? context.Implementation?.ChangedFiles ?? [])
                .Select(file => new FileChange(file.Path, file.Kind)).ToList();
        if (files.Count == 0)
        {
            return;
        }

        body.AppendLine("## Arquivos alterados");
        body.AppendLine("| Arquivo | Alteração | Descrição |").AppendLine("|---|---|---|");
        foreach (var file in files)
        {
            var path = NormalizePath(file.Path);
            var description = descriptions.TryGetValue(path, out var value) ? value
                : testFiles.Contains(path) ? "Teste automatizado (QA)."
                : string.Empty;
            body.AppendLine($"| `{Cell(path)}` | {Kind(file.Kind)} | {Cell(description)} |");
        }

        body.AppendLine();
    }

    private static void AppendTests(StringBuilder body, QaResult? qa)
    {
        if (qa is null)
        {
            return;
        }

        body.AppendLine("## Testes");
        body.AppendLine(Inline(qa.Summary)).AppendLine();

        if (!string.IsNullOrWhiteSpace(qa.TestExecution))
        {
            body.AppendLine($"**Execução (segundo o QA):** {Inline(qa.TestExecution)}").AppendLine();
        }

        if (qa.Scenarios.Count > 0)
        {
            body.AppendLine("| ID | Tipo | Cenário | Requisitos |").AppendLine("|---|---|---|---|");
            foreach (var scenario in qa.Scenarios)
            {
                body.AppendLine(
                    $"| {Cell(scenario.Id)} | {Scenario(scenario.Type)} | **{Cell(scenario.Title)}**<br>Dado {Cell(scenario.Given)}, "
                    + $"quando {Cell(scenario.When)}, então {Cell(scenario.Then)} | {Cell(string.Join(", ", scenario.RequirementIds))} |");
            }

            body.AppendLine();
        }

        var uncovered = qa.Coverage.Where(item => !item.IsCovered).ToList();
        if (uncovered.Count > 0)
        {
            body.AppendLine("**Sem cobertura:**");
            foreach (var item in uncovered)
            {
                body.AppendLine($"- {Inline(item.RequirementId)}: {Inline(item.Notes)}");
            }

            body.AppendLine();
        }
    }

    private static void AppendVerification(StringBuilder body, VerificationResult? verification)
    {
        if (verification is null)
        {
            return;
        }

        body.AppendLine("## Verificação da plataforma");
        body.AppendLine("Executada pela plataforma depois do trabalho dos agentes, na cópia de trabalho.").AppendLine();
        if (verification.Checks.Count == 0)
        {
            body.AppendLine("O projeto não declara comandos de build ou teste; nada foi verificado.").AppendLine();
            return;
        }

        body.AppendLine("| Comando | Linha de comando | Resultado |").AppendLine("|---|---|---|");
        foreach (var check in verification.Checks)
        {
            var outcome = check.Succeeded ? "✅ passou" : $"❌ falhou (código {check.ExitCode})";
            body.AppendLine($"| {Cell(check.Name)} | `{Cell(check.Command)}` | {outcome} |");
        }

        body.AppendLine();
        foreach (var check in verification.Checks.Where(check => !check.Succeeded))
        {
            body.AppendLine($"<details><summary>Final da saída de {Inline(check.Name)}</summary>").AppendLine()
                .AppendLine("```").AppendLine(check.OutputTail.Replace("```", "'''")).AppendLine("```")
                .AppendLine().AppendLine("</details>").AppendLine();
        }
    }

    private static void AppendReview(StringBuilder body, CodeReviewResult? review)
    {
        if (review is null)
        {
            return;
        }

        body.AppendLine("## Revisão da squad");
        body.AppendLine($"**Parecer:** {Verdict(review.Verdict)}").AppendLine();
        body.AppendLine(Inline(review.Summary)).AppendLine();

        if (review.Findings.Count > 0)
        {
            body.AppendLine("| ID | Severidade | Categoria | Achado | Recomendação |").AppendLine("|---|---|---|---|---|");
            foreach (var finding in review.Findings.OrderByDescending(finding => finding.Severity))
            {
                body.AppendLine(
                    $"| {Cell(finding.Id)} | {Severity(finding.Severity)} | {Cell(finding.Category)} | {Cell(finding.Description)} "
                    + $"| {Cell(finding.Recommendation)} |");
            }

            body.AppendLine();
        }

        if (review.TechnicalRisks.Count > 0)
        {
            body.AppendLine("**Riscos técnicos:**");
            foreach (var risk in review.TechnicalRisks)
            {
                body.AppendLine($"- {Inline(risk)}");
            }

            body.AppendLine();
        }
    }

    private static string Limit(string body) => body.Length <= MaxBodyChars
        ? body
        : body[..MaxBodyChars] + "\n\n> Descrição cortada pelo limite do GitHub. O conteúdo completo está no histórico da execução (`show <id>`).\n";

    private static string NormalizePath(string path) => path.Replace('\\', '/').TrimStart('.', '/');

    /// <summary>Texto numa linha só, sem quebrar a formatação ao redor.</summary>
    private static string Inline(string text) => text.ReplaceLineEndings(" ").Trim();

    /// <summary>Texto numa célula de tabela: barras escapadas e quebras como &lt;br&gt;.</summary>
    private static string Cell(string text) => text.Trim().Replace("|", "\\|").ReplaceLineEndings("<br>");

    private static string Kind(FileChangeKind kind) => kind switch
    {
        FileChangeKind.Added => "novo",
        FileChangeKind.Modified => "alterado",
        FileChangeKind.Deleted => "removido",
        FileChangeKind.Renamed => "renomeado",
        _ => kind.ToString(),
    };

    private static string Scenario(ScenarioType type) => type switch
    {
        ScenarioType.Positive => "Positivo",
        ScenarioType.Negative => "Negativo",
        ScenarioType.EdgeCase => "Borda",
        _ => type.ToString(),
    };

    private static string Severity(FindingSeverity severity) => severity switch
    {
        FindingSeverity.Critical => "🔴 Crítica",
        FindingSeverity.High => "🟠 Alta",
        FindingSeverity.Medium => "🟡 Média",
        FindingSeverity.Low => "⚪ Baixa",
        _ => severity.ToString(),
    };

    private static string Verdict(ReviewVerdict verdict) => verdict switch
    {
        ReviewVerdict.Approved => "✅ Aprovada",
        ReviewVerdict.ApprovedWithRemarks => "🟡 Aprovada com ressalvas",
        ReviewVerdict.ChangesRequired => "🔴 Requer ajustes",
        _ => verdict.ToString(),
    };
}
