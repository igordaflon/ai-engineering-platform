using System.ComponentModel;
using System.Diagnostics;

namespace AIEngineeringPlatform.Infrastructure.Workspaces;

/// <summary>Executa o git instalado na máquina, sem interação.</summary>
internal static class GitCli
{
    private static readonly TimeSpan GitTimeout = TimeSpan.FromMinutes(10);

    /// <param name="environment">
    /// Variáveis extras do processo. Credenciais vão por aqui (GIT_CONFIG_*), e não pelos argumentos,
    /// que ficam visíveis na lista de processos e nas mensagens de erro.
    /// </param>
    /// <returns>A saída padrão.</returns>
    /// <exception cref="InvalidOperationException">O git não existe ou o comando falhou.</exception>
    public static async Task<string> RunWithEnvironmentAsync(
        string workingDirectory,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? environment,
        params string[] args)
    {
        var startInfo = new ProcessStartInfo("git") { WorkingDirectory = workingDirectory };
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add("core.quotepath=false");
        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            startInfo.Environment[name] = value;
        }

        ProcessRunner.Result result;
        try
        {
            result = await ProcessRunner.RunAsync(
                startInfo, GitTimeout, maxOutputChars: 2_000_000, cancellationToken, separateStandardError: true);
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException("O git não foi encontrado. Instale o git e deixe-o no PATH.", exception);
        }

        if (!result.Succeeded)
        {
            var details = $"{result.Error} {result.Output}".Trim();
            var command = args.FirstOrDefault(arg => !arg.StartsWith('-') && !arg.Contains('=')) ?? args[0];
            throw new InvalidOperationException($"git {command} falhou (código {result.ExitCode}): {details}");
        }

        return result.Output;
    }

    public static Task<string> RunAsync(string workingDirectory, CancellationToken cancellationToken, params string[] args) =>
        RunWithEnvironmentAsync(workingDirectory, cancellationToken, environment: null, args);
}
