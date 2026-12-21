using System.Diagnostics;
using AIEngineeringPlatform.Core.Workspaces;
using AIEngineeringPlatform.Infrastructure.Projects;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Infrastructure.Workspaces;

/// <summary>Executa um comando declarado pelo projeto no shell do sistema (cmd no Windows, sh nos demais).</summary>
internal sealed class ShellCommandRunner(IOptions<SquadOptions> options, ILogger<ShellCommandRunner> logger) : ICommandRunner
{
    private const int MaxOutputChars = 60_000;

    public async Task<CommandResult> RunShellAsync(
        string commandLine, string workingDirectory, CancellationToken cancellationToken)
    {
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe") { Arguments = $"/d /s /c \"{commandLine}\"" }
            : new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", commandLine } };
        startInfo.WorkingDirectory = workingDirectory;

        var timeout = TimeSpan.FromMinutes(Math.Max(1, options.Value.CommandTimeoutMinutes));
        logger.LogInformation("Executando \"{Command}\" em {Directory}.", commandLine, workingDirectory);

        var result = await ProcessRunner.RunAsync(startInfo, timeout, MaxOutputChars, cancellationToken);
        logger.LogInformation(
            "\"{Command}\" terminou com código {ExitCode}{TimedOut}.",
            commandLine, result.ExitCode, result.TimedOut ? " (tempo esgotado)" : string.Empty);

        return new CommandResult(commandLine, result.ExitCode, result.TimedOut, result.Output);
    }
}
