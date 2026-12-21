namespace AIEngineeringPlatform.Core.Workspaces;

/// <summary>Resultado de um comando. <see cref="Output"/> junta stdout e stderr, na ordem de chegada.</summary>
public sealed record CommandResult(string Command, int ExitCode, bool TimedOut, string Output)
{
    public bool Succeeded => ExitCode == 0 && !TimedOut;
}

/// <summary>
/// Executa comandos declarados pelo projeto (perfil de stack ou constitution). Nunca recebe texto
/// produzido por um modelo: o agente só escolhe o nome de um comando já declarado.
/// </summary>
public interface ICommandRunner
{
    /// <summary>Executa no shell do sistema, com o tempo limite configurado na plataforma.</summary>
    Task<CommandResult> RunShellAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken);
}
