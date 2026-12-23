using AIEngineeringPlatform.Agents.Workflows;
using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Integrations;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;

namespace AIEngineeringPlatform.Cli;

/// <summary>Menu interativo e comandos diretos da plataforma.</summary>
internal sealed class PlatformCli(IServiceScopeFactory scopeFactory, IAnsiConsole console, ExecutionRenderer renderer)
{
    private const int HistoryLimit = 20;

    public Task<int> RunAsync(string[] args) => args switch
    {
        [] => RunMenuAsync(),
        ["new", .. var rest] when ParseFeatureCommand(rest) is { } command => RunCommandAsync(command),
        ["history"] => ShowHistoryAsync(),
        ["show", var id] => ShowDetailsAsync(id, raw: false),
        ["show", var id, "--json"] => ShowDetailsAsync(id, raw: true),
        ["help" or "--help" or "-h"] => Task.FromResult(ShowUsage(ExitCodes.Success)),
        _ => Task.FromResult(ShowUsage(ExitCodes.InvalidUsage)),
    };

    private async Task<int> RunMenuAsync()
    {
        while (true)
        {
            console.WriteLine();
            console.Write(new Rule("[bold blue]AI Engineering Platform[/]").LeftJustified());
            ShowSimulationNotice();
            console.WriteLine("1. Nova funcionalidade");
            console.WriteLine("2. Histórico de execuções");
            console.WriteLine("3. Detalhes de uma execução");
            console.WriteLine("4. Sair");

            switch (Ask("Opção"))
            {
                case "1":
                    await AskFeatureAsync();
                    break;
                case "2":
                    await ShowHistoryAsync();
                    break;
                case "3":
                    await ShowHistoryAsync();
                    if (Ask("Número ou ID da execução (Enter para voltar)") is { Length: > 0 } selection)
                    {
                        await ShowDetailsAsync(selection, raw: false);
                    }

                    break;
                case "4" or null:
                    return ExitCodes.Success;
                default:
                    console.MarkupLine("[yellow]Opção inválida. Informe um número de 1 a 4.[/]");
                    break;
            }
        }
    }

    /// <summary>Pedido de execução vindo da linha de comando ou do menu.</summary>
    /// <param name="WorkItemKey">Card do Jira. Com ele, a demanda vem do card e o PR é sempre aberto.</param>
    private sealed record FeatureCommand(string? Request, string? Repository, string? WorkItemKey, bool OpenPullRequest);

    private async Task AskFeatureAsync()
    {
        var card = Ask("Card do Jira, como KAN-12 (Enter para descrever a demanda)");
        if (card is { Length: > 0 })
        {
            if (WorkItemKeys.Normalize(card) is not { } key)
            {
                console.MarkupLineInterpolated($"[yellow]Card inválido:[/] {card}. Informe a chave (KAN-12) ou o link do card.");
                return;
            }

            if (NormalizePath(Ask("Pasta ou URL do repositório alvo")) is not { } cardRepository)
            {
                console.MarkupLine("[yellow]Com card, o repositório é obrigatório: é nele que a squad abre o pull request.[/]");
                return;
            }

            await RunCommandAsync(new FeatureCommand(null, cardRepository, key, OpenPullRequest: true));
            return;
        }

        if (Ask("Descreva a demanda") is not { Length: > 0 } request)
        {
            console.MarkupLine("[yellow]A demanda não pode ficar vazia.[/]");
            return;
        }

        var repository = NormalizePath(Ask("Pasta ou URL do repositório alvo (Enter para nenhum)"));
        var openPullRequest = repository is not null
            && Ask("Abrir pull request no GitHub? (s/N)") is { } answer
            && answer.StartsWith("s", StringComparison.OrdinalIgnoreCase);
        await RunCommandAsync(new FeatureCommand(request, repository, null, openPullRequest));
    }

    /// <summary>
    /// Lê "&lt;demanda&gt; [--repo &lt;caminho&gt;] [--pr]" ou "--jira &lt;card&gt; --repo &lt;caminho&gt;".
    /// A demanda pode vir em várias palavras.
    /// </summary>
    private static FeatureCommand? ParseFeatureCommand(string[] args)
    {
        var words = new List<string>();
        string? repository = null;
        string? card = null;
        var openPullRequest = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--repo" when i + 1 < args.Length && repository is null:
                    repository = args[++i];
                    break;
                case "--jira" when i + 1 < args.Length && card is null:
                    card = args[++i];
                    break;
                case "--pr":
                    openPullRequest = true;
                    break;
                case "--repo" or "--jira":
                    return null;
                default:
                    words.Add(args[i]);
                    break;
            }
        }

        var request = string.Join(' ', words);
        var normalizedRepository = NormalizePath(repository);
        if (card is not null)
        {
            // Com card, a demanda é o próprio card, e o repositório recebe o PR.
            return WorkItemKeys.Normalize(card) is { } key && words.Count == 0 && normalizedRepository is not null
                ? new FeatureCommand(null, normalizedRepository, key, OpenPullRequest: true)
                : null;
        }

        if (string.IsNullOrWhiteSpace(request) || (openPullRequest && normalizedRepository is null))
        {
            return null;
        }

        return new FeatureCommand(request, normalizedRepository, null, openPullRequest);
    }

    private async Task<int> RunCommandAsync(FeatureCommand command)
    {
        if (command.WorkItemKey is not { } key)
        {
            return await RunFeatureAsync(new FeatureDeliveryRequest(command.Request!, command.Repository, OpenPullRequest: command.OpenPullRequest));
        }

        WorkItem workItem;
        try
        {
            using var scope = scopeFactory.CreateScope();
            workItem = await scope.ServiceProvider.GetRequiredService<IWorkItemTracker>().GetAsync(key, CancellationToken.None);
        }
        catch (IntegrationException exception)
        {
            console.MarkupLineInterpolated($"[red]Não foi possível ler o card {key}:[/] {exception.Message}");
            return ExitCodes.Failure;
        }

        renderer.RenderWorkItem(workItem);
        return await RunFeatureAsync(FeatureDeliveryRequest.FromWorkItem(workItem, command.Repository!));
    }

    /// <summary>Pastas locais viram caminho absoluto; URLs de repositório são mantidas.</summary>
    private static string? NormalizePath(string? path)
    {
        var value = path?.Trim().Trim('"');
        return string.IsNullOrWhiteSpace(value) ? null
            : value.Contains("://", StringComparison.Ordinal) || value.StartsWith("git@", StringComparison.Ordinal) ? value
            : Path.GetFullPath(value);
    }

    private async Task<int> RunFeatureAsync(FeatureDeliveryRequest request)
    {
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler onCancel = (_, eventArgs) =>
        {
            // Encerra a execução de forma ordenada, para que o cancelamento fique registrado.
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        Console.CancelKeyPress += onCancel;
        try
        {
            ShowSimulationNotice();
            if (request.RepositoryPath is { } repositoryPath)
            {
                console.MarkupLineInterpolated($"[grey]Repositório alvo:[/] {repositoryPath}");
            }

            if (request.OpenPullRequest)
            {
                console.MarkupLine(request.WorkItem is { } workItem
                    ? $"[grey]Ao final: pull request no GitHub e card {Markup.Escape(workItem.Key)} movido para validação.[/]"
                    : "[grey]Ao final: pull request no GitHub.[/]");
            }

            console.MarkupLine("[grey]Workflow Software Feature Delivery em andamento. Ctrl+C cancela.[/]");

            await using var scope = scopeFactory.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<FeatureDeliveryService>();
            var execution = await service.RunAsync(request, ShowProgress, cancellation.Token);

            renderer.RenderSummary(execution);
            return execution.Status == ExecutionStatus.Completed ? ExitCodes.Success : ExitCodes.Failure;
        }
        finally
        {
            Console.CancelKeyPress -= onCancel;
        }
    }

    private void ShowProgress(AgentExecution agent)
    {
        if (agent.Status == ExecutionStatus.Running)
        {
            console.WriteLine();
            console.MarkupLine($"[blue]► Etapa {agent.Sequence}:[/] {Labels.Agent(agent.AgentId)} em execução...");
        }
        else
        {
            renderer.RenderAgent(agent);
        }
    }

    private async Task<int> ShowHistoryAsync()
    {
        renderer.RenderHistory(await ListRecentAsync());
        return ExitCodes.Success;
    }

    /// <param name="selection">ID da execução ou a posição dela no histórico.</param>
    private async Task<int> ShowDetailsAsync(string selection, bool raw)
    {
        Guid? id = null;
        if (Guid.TryParse(selection, out var parsed))
        {
            id = parsed;
        }
        else if (int.TryParse(selection, out var position) && position > 0)
        {
            id = (await ListRecentAsync()).ElementAtOrDefault(position - 1)?.Id;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IExecutionRepository>();
        if (id is null || await repository.FindAsync(id.Value) is not { } execution)
        {
            console.MarkupLineInterpolated($"[yellow]Execução não encontrada:[/] {selection}");
            return ExitCodes.Failure;
        }

        if (raw)
        {
            renderer.RenderRaw(execution);
        }
        else
        {
            renderer.RenderDetails(execution);
        }

        return ExitCodes.Success;
    }

    private async Task<IReadOnlyList<ExecutionSummary>> ListRecentAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IExecutionRepository>().ListRecentAsync(HistoryLimit);
    }

    private void ShowSimulationNotice()
    {
        using var scope = scopeFactory.CreateScope();
        var simulated = AgentIds.All
            .Where(agentId => scope.ServiceProvider.GetRequiredKeyedService<AgentProviderInfo>(agentId).IsSimulated)
            .ToList();

        if (simulated.Count == AgentIds.All.Count)
        {
            console.MarkupLine("[black on yellow] MODO DE SIMULAÇÃO [/] [yellow]Respostas geradas localmente, sem uso de IA.[/]");
        }
        else if (simulated.Count > 0)
        {
            console.MarkupLine($"[yellow]Agentes em simulação, sem uso de IA: {string.Join(", ", simulated)}.[/]");
        }
    }

    /// <returns>O texto informado, ou nulo quando a entrada termina.</returns>
    private string? Ask(string label)
    {
        console.Markup($"[bold]{label}:[/] ");
        return Console.ReadLine()?.Trim();
    }

    private int ShowUsage(int exitCode)
    {
        console.WriteLine("""
            Uso:
              (sem argumentos)        Abre o menu interativo
              new "<demanda>" [--repo <pasta|url>] [--pr]
                                      Executa o workflow Software Feature Delivery. Com --repo, os
                                      agentes seguem a constitution e o perfil de stack do repositório.
                                      Com --pr, abre um pull request no GitHub com o commit da squad
              new --jira <card> --repo <pasta|url>
                                      Usa o card do Jira como demanda (título, descrição e critérios
                                      de aceite), abre o pull request e move o card para validação
              history                 Lista as execuções mais recentes
              show <nº|id> [--json]   Exibe uma execução; --json mostra entradas e saídas completas
              serve                   Automação: pega os cards de Automation:ReadyStatus no Jira, um
                                      por vez, e abre o painel web (Dashboard:Url) com o andamento
              dashboard               Abre só o painel web, sem automação
            """);
        return exitCode;
    }
}
