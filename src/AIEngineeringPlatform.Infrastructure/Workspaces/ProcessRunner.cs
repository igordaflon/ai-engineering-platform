using System.Diagnostics;
using System.Text;

namespace AIEngineeringPlatform.Infrastructure.Workspaces;

/// <summary>
/// Executa um processo sem interação: entrada fechada, saída capturada e limitada, árvore de processos
/// encerrada em caso de tempo esgotado ou cancelamento.
/// </summary>
internal static class ProcessRunner
{
    /// <param name="Error">stderr, quando capturado à parte; senão, vazio e incluído em <paramref name="Output"/>.</param>
    public sealed record Result(int ExitCode, bool TimedOut, string Output, string Error)
    {
        public bool Succeeded => ExitCode == 0 && !TimedOut;
    }

    /// <param name="separateStandardError">
    /// Verdadeiro para saídas que serão interpretadas, como as do git. Falso para logs de build e teste,
    /// em que a ordem entre stdout e stderr ajuda a entender o erro.
    /// </param>
    public static async Task<Result> RunAsync(
        ProcessStartInfo startInfo,
        TimeSpan timeout,
        int maxOutputChars,
        CancellationToken cancellationToken,
        bool separateStandardError = false)
    {
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        startInfo.RedirectStandardInput = true;
        startInfo.UseShellExecute = false;
        startInfo.CreateNoWindow = true;
        startInfo.StandardOutputEncoding = Encoding.UTF8;
        startInfo.StandardErrorEncoding = Encoding.UTF8;

        // Nada deve esperar por entrada do usuário: sem prompt de credencial do git, ferramentas em modo CI.
        startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
        startInfo.Environment["CI"] = "true";
        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";

        var output = new BoundedBuffer(maxOutputChars);
        var error = separateStandardError ? new BoundedBuffer(maxOutputChars) : output;
        using var process = new Process { StartInfo = startInfo };
        process.OutputDataReceived += (_, e) => output.AppendLine(e.Data);
        process.ErrorDataReceived += (_, e) => error.AppendLine(e.Data);
        var errorText = () => separateStandardError ? error.ToString() : string.Empty;

        process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
            process.WaitForExit(); // Garante que toda a saída assíncrona foi lida.
            return new Result(process.ExitCode, TimedOut: false, output.ToString(), errorText());
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            cancellationToken.ThrowIfCancellationRequested();
            return new Result(
                -1, TimedOut: true,
                output + $"{Environment.NewLine}[Tempo limite de {timeout.TotalMinutes:0} min esgotado.]",
                errorText());
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // O processo já terminou.
        }
    }

    /// <summary>Guarda apenas o final da saída: em build e teste, o que importa está no fim.</summary>
    private sealed class BoundedBuffer(int maxChars)
    {
        private readonly StringBuilder _builder = new();
        private readonly Lock _lock = new();
        private bool _truncated;

        public void AppendLine(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (_lock)
            {
                _builder.AppendLine(line);
                if (_builder.Length > maxChars * 2)
                {
                    _builder.Remove(0, _builder.Length - maxChars);
                    _truncated = true;
                }
            }
        }

        public override string ToString()
        {
            lock (_lock)
            {
                var text = _builder.Length > maxChars ? _builder.ToString(_builder.Length - maxChars, maxChars) : _builder.ToString();
                return _truncated || _builder.Length > maxChars ? "[... início da saída omitido ...]" + Environment.NewLine + text : text;
            }
        }
    }
}
