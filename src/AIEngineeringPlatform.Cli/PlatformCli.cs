using AIEngineeringPlatform.Agents.Workflows;
using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.FeatureDelivery;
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
        ["new", .. var rest] when ParseFeatureCommand(rest) is { } command => RunSimulationAsync(command),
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
            console.WriteLine("1. Nova funcionalidade (simulação)");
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

    /// <summary>Pedido de execução de demonstração, vindo da linha de comando ou do menu.</summary>
    private sealed record FeatureCommand(string Request, string? Repository);

    private async Task AskFeatureAsync()
    {
        if (Ask("Descreva a demanda") is not { Length: > 0 } request)
        {
            console.MarkupLine("[yellow]A demanda não pode ficar vazia.[/]");
            return;
        }

        var repository = NormalizePath(Ask("Pasta ou URL do repositório alvo (Enter para nenhum)"));
        await RunSimulationAsync(new FeatureCommand(request, repository));
    }

    /// <summary>
    /// Lê "&lt;demanda&gt; [--repo &lt;caminho&gt;]". A demanda pode vir em várias palavras. Não há --pr nem --jira:
    /// pela CLI nada sai da máquina.
    /// </summary>
    private static FeatureCommand? ParseFeatureCommand(string[] args)
    {
        var words = new List<string>();
        string? repository = null;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--repo" when i + 1 < args.Length && repository is null:
                    repository = args[++i];
                    break;
                case "--repo" or "--pr" or "--jira":
                    return null;
                default:
                    words.Add(args[i]);
                    break;
            }
        }

        var request = string.Join(' ', words);
        return string.IsNullOrWhiteSpace(request) ? null : new FeatureCommand(request, NormalizePath(repository));
    }

    /// <summary>
    /// Pela CLI, só demonstração: todos os agentes simulados, sem PR e sem card. Uma execução real só começa
    /// pelo painel, por um Tech Lead que assinou a spec aprovada.
    /// </summary>
    private async Task<int> RunSimulationAsync(FeatureCommand command)
    {
        if (!AllAgentsSimulated())
        {
            console.MarkupLine("[red]A CLI só executa em modo de simulação.[/]");
            console.MarkupLine("Há agentes configurados com um provedor real. Execuções reais começam pelo painel: o card passa pela spec, "
                + "pelas assinaturas, e um Tech Lead que assinou inicia o desenvolvimento.");
            console.MarkupLine("[grey]Para demonstrar pela CLI, use AI:DefaultProvider = Demo, sem provedor próprio em AI:Agents.[/]");
            return ExitCodes.InvalidUsage;
        }

        return await RunFeatureAsync(new FeatureDeliveryRequest(command.Request, command.Repository));
    }

    private bool AllAgentsSimulated()
    {
        using var scope = scopeFactory.CreateScope();
        return AgentIds.All.All(agentId => scope.ServiceProvider.GetRequiredKeyedService<AgentProviderInfo>(agentId).IsSimulated);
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

            console.MarkupLine("[grey]Workflow Software Feature Delivery em simulação. Nada é enviado: sem PR e sem card. Ctrl+C cancela.[/]");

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
              new "<demanda>" [--repo <pasta|url>]
                                      Demonstração do workflow Software Feature Delivery, só em modo de
                                      simulação. Com --repo, a squad trabalha numa cópia local do
                                      repositório. Nada é enviado: sem PR e sem card.
              history                 Lista as execuções mais recentes
              show <nº|id> [--json]   Exibe uma execução; --json mostra entradas e saídas completas
              serve                   Automação: gera as specs dos cards de Automation:SpecRequestStatus e
                                      desenvolve as specs que um Tech Lead aprovou e iniciou no painel
              dashboard               Abre só o painel web, sem automação

            Execuções reais começam só pelo painel: card → spec → clarify → quality → assinaturas →
            "Iniciar" por um Tech Lead que assinou.
            """);
        return exitCode;
    }
}
