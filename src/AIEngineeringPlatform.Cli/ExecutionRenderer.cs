using System.Text.Json;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Integrations;
using Spectre.Console;

namespace AIEngineeringPlatform.Cli;

/// <summary>Apresenta execuções no terminal. Usa os dados persistidos, tanto ao vivo quanto no histórico.</summary>
internal sealed class ExecutionRenderer(IAnsiConsole console)
{
    private static readonly JsonSerializerOptions IndentedJson = new(FeatureDeliveryJson.Options) { WriteIndented = true };

    public void RenderHistory(IReadOnlyList<ExecutionSummary> executions)
    {
        if (executions.Count == 0)
        {
            console.MarkupLine("[grey]Nenhuma execução registrada.[/]");
            return;
        }

        var table = new Table().Border(TableBorder.Rounded).AddColumns("#", "Início", "Status", "Etapas", "Demanda");
        foreach (var (index, execution) in executions.Index())
        {
            var status = Labels.Status(execution.Status);
            var simulated = execution.IsSimulated ? "[yellow]SIMULADA[/] " : string.Empty;
            table.AddRow(
                $"{index + 1}",
                Labels.Date(execution.CreatedAt),
                $"[{status.Color}]{status.Text}[/]",
                $"{execution.CompletedAgents}/{execution.TotalAgents}",
                $"{simulated}{Markup.Escape(Labels.FirstLine(execution.OriginalRequest))}\n[grey]{execution.Id}[/]");
        }

        console.Write(table);
    }

    public void RenderDetails(Execution execution)
    {
        RenderSummary(execution);
        foreach (var agent in execution.AgentExecutions)
        {
            RenderAgent(agent);
        }
    }

    /// <summary>Conteúdo integral trocado com cada agente, para rastreabilidade.</summary>
    public void RenderRaw(Execution execution)
    {
        RenderSummary(execution);
        foreach (var agent in execution.AgentExecutions)
        {
            RenderAgentHeader(agent);
            WriteJson("Entrada", agent.Input);
            WriteJson("Saída", agent.Output);
        }
    }

    public void RenderSummary(Execution execution)
    {
        var status = Labels.Status(execution.Status);
        var grid = new Grid().AddColumn(new GridColumn().NoWrap()).AddColumn();
        grid.AddRow("[bold]Execução[/]", $"{execution.Id}");
        grid.AddRow("[bold]Workflow[/]", Markup.Escape(execution.WorkflowName));
        grid.AddRow("[bold]Demanda[/]", Markup.Escape(Labels.FirstLine(execution.OriginalRequest)));
        grid.AddRow("[bold]Status[/]", $"[{status.Color}]{status.Text}[/]");
        grid.AddRow("[bold]Início[/]", Labels.Date(execution.StartedAt));
        grid.AddRow("[bold]Término[/]", Labels.Date(execution.CompletedAt));
        grid.AddRow("[bold]Duração[/]", Labels.Duration(execution.Duration));
        grid.AddRow("[bold]Etapas concluídas[/]",
            $"{execution.AgentExecutions.Count(agent => agent.Status == ExecutionStatus.Completed)} de {execution.AgentExecutions.Count}");
        if (execution.TotalUsage is { IsAvailable: true } usage)
        {
            grid.AddRow("[bold]Consumo[/]", Markup.Escape(Labels.Usage(usage)));
        }

        if (ReadReview(execution) is { } review)
        {
            var verdict = Labels.Verdict(review.Verdict);
            grid.AddRow("[bold]Parecer da revisão[/]", $"[{verdict.Color}]{verdict.Text}[/] ({review.Findings.Count} achados)");
        }

        if (execution.Repository is { } repository)
        {
            grid.AddRow("[bold]Repositório[/]", Markup.Escape(repository));
            grid.AddRow("[bold]Branch[/]", Markup.Escape(execution.BranchName ?? "—"));
            grid.AddRow("[bold]Cópia de trabalho[/]", Markup.Escape(execution.WorkspacePath ?? "—"));
            grid.AddRow("[bold]Commit[/]", execution.CommitSha is { } commit
                ? Markup.Escape(commit)
                : execution.Status == ExecutionStatus.Completed ? "[grey]nenhuma alteração[/]" : "[grey]não realizado[/]");
        }

        if (execution.PullRequestUrl is { } pullRequest)
        {
            var draft = execution.PullRequestIsDraft == true ? " [yellow](rascunho)[/]" : string.Empty;
            grid.AddRow("[bold]Pull request[/]", $"[link]{Markup.Escape(pullRequest)}[/]{draft}");
        }
        else if (execution.AgentExecutions.Any(agent => agent.AgentId == StepIds.Publication))
        {
            grid.AddRow("[bold]Pull request[/]", "[grey]não aberto[/]");
        }

        if (execution.WorkItemKey is { } workItem)
        {
            var moved = ReadPublication(execution)?.WorkItemStatus is { } workItemStatus
                ? $" · movido para \"{Markup.Escape(workItemStatus)}\""
                : " [grey]· não movido[/]";
            grid.AddRow("[bold]Card[/]", $"{Markup.Escape(workItem)}{moved}");
        }

        if (execution.ErrorMessage is { } error)
        {
            grid.AddRow("[bold]Erro[/]", $"[red]{Markup.Escape(error)}[/]");
        }

        var title = execution.IsSimulated ? "Resultado da execução — SIMULADA" : "Resultado da execução";
        console.WriteLine();
        console.Write(new Panel(grid).Header(title).Border(BoxBorder.Rounded).Expand());
    }

    public void RenderAgent(AgentExecution agent)
    {
        RenderAgentHeader(agent);
        if (agent.ErrorMessage is { } error)
        {
            console.MarkupLineInterpolated($"[red]{error}[/]");
        }

        if (agent.Output is null)
        {
            return;
        }

        if (!TryRenderTyped(agent.AgentId, agent.Output))
        {
            console.MarkupLine("[yellow]Resposta fora do contrato esperado. Conteúdo recebido:[/]");
            console.WriteLine(agent.Output);
        }
    }

    private void RenderAgentHeader(AgentExecution agent)
    {
        var status = Labels.Status(agent.Status);
        console.WriteLine();
        console.Write(new Rule($"[bold]{agent.Sequence}. {Labels.Agent(agent.AgentId)}[/]").LeftJustified());
        console.MarkupLine(
            (agent.IsSimulated ? "[yellow bold]SIMULADO[/] " : string.Empty)
            + $"[{status.Color}]{status.Text}[/] [grey]em {Labels.Duration(agent.Duration)} · provedor {Markup.Escape(agent.Provider)} · "
            + $"modelo {Markup.Escape(agent.Model)} · consumo {Labels.Usage(agent.Usage)}[/]");
    }

    private bool TryRenderTyped(string stepId, string output)
    {
        try
        {
            switch (StepIds.BaseId(stepId))
            {
                case AgentIds.Requirements: Render(Read<RequirementsResult>(output)); return true;
                case AgentIds.Architecture: Render(Read<ArchitectureResult>(output)); return true;
                case AgentIds.Developer: Render(Read<ImplementationResult>(output)); return true;
                case AgentIds.QA: Render(Read<QaResult>(output)); return true;
                case AgentIds.CodeReviewer: Render(Read<CodeReviewResult>(output)); return true;
                case StepIds.Verification: Render(Read<VerificationResult>(output)); return true;
                case StepIds.Publication: Render(Read<PublicationResult>(output)); return true;
                default: return false;
            }
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private void Render(RequirementsResult result)
    {
        Summary(result.Summary);
        Section("Problema de negócio", [result.BusinessProblem]);
        Section("Requisitos funcionais", result.FunctionalRequirements.Select(Describe));
        Section("Requisitos não funcionais", result.NonFunctionalRequirements.Select(Describe));
        Section("Regras de negócio", result.BusinessRules.Select(Describe));
        Section("Restrições", result.Constraints);
        Section("Premissas", result.Assumptions);
        Section("Ambiguidades", result.Ambiguities);
        Section("Riscos", result.Risks);
    }

    private void Render(ArchitectureResult result)
    {
        Summary(result.Summary);
        Section("Abordagem", [result.Approach]);
        Section("Componentes", result.Components.Select(item => $"{item.Name}: {item.Responsibility}{References(item.RequirementIds)}"));
        Section("Contratos", result.Contracts.Select(item => $"{item.Name}: {item.Description}"));
        Section("Integrações", result.Integrations);
        Section("Decisões", result.Decisions.Select(item => $"{item.Title}: {item.Decision} Motivo: {item.Rationale}"));
        Section("Impactos técnicos", result.TechnicalImpacts);
        Section("Riscos", result.Risks);
    }

    private void Render(ImplementationResult result)
    {
        Summary(result.Summary);
        Section("Passos", result.Steps.Select(item => $"{item.Description}{References(item.RequirementIds)}"), numbered: true);
        Section("Elementos de código", result.Elements.Select(item => $"{item.Name} ({item.Kind}): {item.Description}"));
        foreach (var sample in result.CodeSamples)
        {
            console.Write(new Panel(new Text(sample.Code)).Header($"{Markup.Escape(sample.Title)} ({Markup.Escape(sample.Language)})").Border(BoxBorder.Square));
        }

        Section("Arquivos alterados", (result.ChangedFiles ?? []).Select(
            item => $"{item.Path} ({Labels.FileChange(item.Kind)}): {item.Description}"));
        Section("Achados tratados", result.AddressedFindings ?? []);
        Section("Dependências", result.Dependencies);
        Section("Impactos", result.Impacts);
    }

    private void Render(VerificationResult result)
    {
        foreach (var check in result.Checks)
        {
            var outcome = check.Succeeded ? "[green]passou[/]" : $"[red]falhou (código {check.ExitCode})[/]";
            console.MarkupLine($"[bold]{Markup.Escape(check.Name)}[/] [grey]({Markup.Escape(check.Command)})[/]: {outcome}");
            if (!check.Succeeded)
            {
                console.Write(new Panel(new Text(check.OutputTail)).Header("Final da saída").Border(BoxBorder.Square));
            }
        }

        if (result.Checks.Count == 0)
        {
            console.MarkupLine("[yellow]O projeto não declara comandos de build ou teste; nada foi verificado.[/]");
        }

        Section("Arquivos alterados", result.ChangedFiles.Select(item => $"{item.Path} ({Labels.FileChange(item.Kind)})"));
    }

    private void Render(PublicationResult result)
    {
        var draft = result.IsDraft ? " [yellow](rascunho: a revisão pediu ajustes)[/]" : string.Empty;
        console.MarkupLine($"[bold]Pull request #{result.PullRequestNumber}:[/] [link]{Markup.Escape(result.PullRequestUrl)}[/]{draft}");
        if (result.WorkItemKey is { } key)
        {
            console.MarkupLine($"[bold]Card {Markup.Escape(key)}:[/] {Markup.Escape(result.WorkItemStatus ?? "—")}");
        }
    }

    /// <summary>O card lido do Jira, antes de a execução começar.</summary>
    public void RenderWorkItem(WorkItem workItem)
    {
        var grid = new Grid().AddColumn(new GridColumn().NoWrap()).AddColumn();
        grid.AddRow("[bold]Card[/]", $"[link={Markup.Escape(workItem.Url)}]{Markup.Escape(workItem.Key)}[/] · {Markup.Escape(workItem.Title)}");
        grid.AddRow("[bold]Status[/]", Markup.Escape(workItem.Status));
        grid.AddRow("[bold]Critérios de aceite[/]", workItem.AcceptanceCriteria.Count > 0
            ? $"{workItem.AcceptanceCriteria.Count} encontrados na descrição"
            : "[yellow]nenhum encontrado na descrição[/] [grey](use um título \"Critérios de aceite\" seguido de uma lista)[/]");

        console.WriteLine();
        console.Write(new Panel(grid).Header("Card do Jira").Border(BoxBorder.Rounded).Expand());
        Section("Critérios de aceite", workItem.AcceptanceCriteria);
    }

    private void Render(QaResult result)
    {
        Summary(result.Summary);
        var table = new Table().Border(TableBorder.Rounded).AddColumns("ID", "Tipo", "Cenário", "Requisitos");
        foreach (var scenario in result.Scenarios)
        {
            table.AddRow(
                Markup.Escape(scenario.Id),
                Labels.Scenario(scenario.Type),
                $"[bold]{Markup.Escape(scenario.Title)}[/]\nDado {Markup.Escape(scenario.Given)}, quando {Markup.Escape(scenario.When)}, "
                + $"então {Markup.Escape(scenario.Then)}",
                Markup.Escape(string.Join(", ", scenario.RequirementIds)));
        }

        console.Write(table);
        Section("Cobertura", result.Coverage.Select(item => $"{item.RequirementId}: {(item.IsCovered ? "coberto" : "NÃO coberto")} ({item.Notes})"));
        Section("Arquivos de teste", result.TestFiles ?? []);
        if (!string.IsNullOrWhiteSpace(result.TestExecution))
        {
            Section("Execução dos testes", [result.TestExecution]);
        }

        Section("Riscos de regressão", result.RegressionRisks);
    }

    private void Render(CodeReviewResult result)
    {
        Summary(result.Summary);
        var verdict = Labels.Verdict(result.Verdict);
        console.MarkupLine($"[bold]Parecer:[/] [{verdict.Color}]{verdict.Text}[/]");
        Section("Pontos positivos", result.Strengths);

        if (result.Findings.Count > 0)
        {
            var table = new Table().Border(TableBorder.Rounded).AddColumns("ID", "Severidade", "Categoria", "Achado e recomendação");
            foreach (var finding in result.Findings)
            {
                var severity = Labels.Severity(finding.Severity);
                table.AddRow(
                    Markup.Escape(finding.Id),
                    $"[{severity.Color}]{severity.Text}[/]",
                    Markup.Escape(finding.Category),
                    $"{Markup.Escape(finding.Description)}\n[grey]Motivo:[/] {Markup.Escape(finding.Justification)}\n"
                    + $"[grey]Recomendação:[/] {Markup.Escape(finding.Recommendation)}");
            }

            console.Write(table);
        }

        Section("Riscos técnicos", result.TechnicalRisks);
    }

    private void Summary(string text) => console.Write(new Text(text + "\n", new Style(decoration: Decoration.Italic)));

    private void Section(string title, IEnumerable<string> items, bool numbered = false)
    {
        var lines = items.ToList();
        if (lines.Count == 0)
        {
            return;
        }

        console.MarkupLine($"[bold]{title}[/]");
        var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadLeft(2).PadRight(1)).AddColumn(new GridColumn().PadRight(0));
        foreach (var (index, line) in lines.Index())
        {
            grid.AddRow(new Text(numbered ? $"{index + 1}." : "•"), new Text(line));
        }

        console.Write(grid);
    }

    private void WriteJson(string title, string? json)
    {
        console.MarkupLine($"[bold]{title}[/]");
        console.Profile.Out.Writer.WriteLine(Indent(json) ?? "(sem conteúdo)");
    }

    private static string? Indent(string? json)
    {
        try
        {
            return json is null ? null : JsonSerializer.Serialize(JsonSerializer.Deserialize<JsonElement>(json), IndentedJson);
        }
        catch (JsonException)
        {
            return json;
        }
    }

    /// <summary>A revisão que vale: a final, quando houve rodada de correção, ou a primeira.</summary>
    private static CodeReviewResult? ReadReview(Execution execution)
    {
        var output = execution.AgentExecutions
            .LastOrDefault(agent => StepIds.BaseId(agent.AgentId) == AgentIds.CodeReviewer && agent.Status == ExecutionStatus.Completed)?.Output;
        return output is null ? null : Read<CodeReviewResult>(output);
    }

    private static PublicationResult? ReadPublication(Execution execution)
    {
        var output = execution.AgentExecutions
            .LastOrDefault(agent => agent.AgentId == StepIds.Publication && agent.Status == ExecutionStatus.Completed)?.Output;
        try
        {
            return output is null ? null : Read<PublicationResult>(output);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static T Read<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, FeatureDeliveryJson.Options) ?? throw new JsonException("Conteúdo vazio.");

    private static string Describe(RequirementItem item) => $"{item.Id}: {item.Description}";

    private static string References(IReadOnlyList<string> ids) => ids.Count == 0 ? string.Empty : $" [{string.Join(", ", ids)}]";
}
