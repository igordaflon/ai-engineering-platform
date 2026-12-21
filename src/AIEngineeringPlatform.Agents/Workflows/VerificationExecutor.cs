using System.Text.Json;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Workspaces;
using Microsoft.Agents.AI.Workflows;

namespace AIEngineeringPlatform.Agents.Workflows;

/// <summary>
/// Etapa da plataforma, sem modelo: executa build e testes na cópia de trabalho e lista os arquivos
/// alterados. O revisor recebe esse resultado, e não a palavra dos agentes sobre o estado do código.
/// </summary>
internal sealed class VerificationExecutor(
    string stepId,
    RepositoryWorkspace workspace,
    IReadOnlyDictionary<string, string> commands,
    ICommandRunner commandRunner,
    IWorkspaceManager workspaceManager)
    : Executor<FeatureDeliveryContext, FeatureDeliveryContext>(stepId)
{
    /// <summary>Comandos verificados, em ordem. Um build que falha dispensa os testes.</summary>
    private static readonly string[] CheckedCommands = ["build", "test"];

    private const int MaxOutputTailChars = 4_000;

    public override async ValueTask<FeatureDeliveryContext> HandleAsync(
        FeatureDeliveryContext message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        var planned = CheckedCommands.Where(commands.ContainsKey).ToDictionary(name => name, name => commands[name]);
        var input = JsonSerializer.Serialize(new { workspace = workspace.RootPath, commands = planned }, FeatureDeliveryJson.Options);
        await context.AddEventAsync(new AgentStepStartedEvent(Id, agentId: null, input), cancellationToken);

        var checks = new List<CommandCheck>();
        foreach (var (name, commandLine) in planned)
        {
            var result = await commandRunner.RunShellAsync(commandLine, workspace.RootPath, cancellationToken);
            checks.Add(new CommandCheck(name, commandLine, result.Succeeded, result.ExitCode, Tail(result.Output)));
            if (!result.Succeeded)
            {
                break;
            }
        }

        var verification = new VerificationResult(checks, await workspaceManager.GetChangesAsync(workspace, cancellationToken));
        await context.AddEventAsync(
            new AgentRespondedEvent(Id, JsonSerializer.Serialize(verification, FeatureDeliveryJson.Options), usage: null),
            cancellationToken);

        return message with { Verification = verification };
    }

    private static string Tail(string output) =>
        output.Length <= MaxOutputTailChars ? output : "[... início omitido ...]\n" + output[^MaxOutputTailChars..];
}
