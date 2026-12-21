using System.ComponentModel;
using System.Text;
using System.Text.RegularExpressions;
using AIEngineeringPlatform.Core.Workspaces;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace AIEngineeringPlatform.Agents.Tools;

/// <summary>
/// Ferramentas dos agentes sobre a cópia de trabalho de uma execução. Todo caminho é resolvido a partir
/// da raiz da cópia e não pode sair dela, nem tocar em .git ou .squad (as regras do próprio projeto).
/// Erros esperados voltam como texto, para que o agente corrija o pedido e continue.
/// </summary>
internal sealed class WorkspaceTools(
    RepositoryWorkspace workspace,
    IReadOnlyDictionary<string, string> commands,
    ICommandRunner commandRunner,
    IWorkspaceManager workspaceManager,
    ILogger logger)
{
    private const int MaxListEntries = 400;
    private const int MaxSearchMatches = 100;
    private const int MaxReadLines = 2000;
    private const long MaxFileBytes = 2_000_000;
    private const int MaxCommandOutputChars = 15_000;

    private static readonly HashSet<string> IgnoredDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", ".idea", "bin", "obj", "node_modules", "packages", "TestResults", "__pycache__", ".venv", "target", "dist",
    };

    private static readonly string[] ProtectedDirectories = [".git", ".squad"];

    private readonly string _root = Path.GetFullPath(workspace.RootPath);

    /// <summary>Leitura e busca. Para quem analisa sem alterar.</summary>
    public IList<AITool> ReadOnly() =>
    [
        AIFunctionFactory.Create(ListFiles, "list_files",
            "Lista arquivos e pastas do repositório, a partir de uma pasta, até a profundidade informada. Pastas de build e dependências são omitidas."),
        AIFunctionFactory.Create(ReadFile, "read_file",
            "Lê um arquivo de texto. As linhas vêm numeradas; o número e a tabulação não fazem parte do arquivo."),
        AIFunctionFactory.Create(SearchFiles, "search_files",
            "Procura uma expressão regular (.NET) no conteúdo dos arquivos. Devolve caminho:linha: trecho."),
    ];

    /// <summary>Leitura, escrita e os comandos declarados pelo projeto.</summary>
    public IList<AITool> Writer() =>
    [
        .. ReadOnly(),
        AIFunctionFactory.Create(WriteFile, "write_file",
            "Cria ou substitui um arquivo inteiro. Para mudar parte de um arquivo existente, prefira edit_file."),
        AIFunctionFactory.Create(EditFile, "edit_file",
            "Substitui um trecho exato de um arquivo. O trecho deve aparecer uma única vez; inclua linhas vizinhas para torná-lo único."),
        AIFunctionFactory.Create(DeleteFile, "delete_file", "Remove um arquivo."),
        AIFunctionFactory.Create(RunCommand, "run_command",
            $"Executa um comando declarado pelo projeto, pelo nome. Disponíveis: {DescribeCommands()}. Devolve o código de saída e o final da saída."),
    ];

    /// <summary>Leitura e o diff das alterações. Para a revisão.</summary>
    public IList<AITool> Reviewer() =>
    [
        .. ReadOnly(),
        AIFunctionFactory.Create(GetDiff, "get_diff",
            "Mostra o diff de todas as alterações feitas na cópia de trabalho, incluindo arquivos novos."),
    ];

    private string ListFiles(
        [Description("Pasta relativa à raiz. Vazio para a raiz.")] string directory = "",
        [Description("Profundidade máxima, de 1 a 6.")] int maxDepth = 3)
    {
        if (!TryResolve(directory, out var start, out var error))
        {
            return error;
        }

        if (!Directory.Exists(start))
        {
            return $"Erro: a pasta \"{directory}\" não existe.";
        }

        var lines = new List<string>();
        var truncated = false;

        void Walk(string path, int depth)
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(path).Order(StringComparer.OrdinalIgnoreCase))
            {
                if (lines.Count >= MaxListEntries)
                {
                    truncated = true;
                    return;
                }

                var name = Path.GetFileName(entry);
                var isDirectory = Directory.Exists(entry);
                if (isDirectory && IgnoredDirectories.Contains(name))
                {
                    continue;
                }

                lines.Add($"{new string(' ', (depth - 1) * 2)}{name}{(isDirectory ? "/" : string.Empty)}");
                if (isDirectory && depth < Math.Clamp(maxDepth, 1, 6))
                {
                    Walk(entry, depth + 1);
                }
            }
        }

        Walk(start, 1);
        logger.LogDebug("list_files {Directory}: {Count} entradas.", directory, lines.Count);

        if (lines.Count == 0)
        {
            return "(pasta vazia)";
        }

        return string.Join('\n', lines) + (truncated ? $"\n[... lista cortada em {MaxListEntries} entradas; liste uma subpasta ...]" : string.Empty);
    }

    private async Task<string> ReadFile(
        [Description("Caminho relativo à raiz do repositório.")] string path,
        [Description("Primeira linha a ler, a partir de 1.")] int startLine = 1,
        [Description("Quantidade de linhas, até 2000.")] int lineCount = 500,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveFile(path, out var fullPath, out var error))
        {
            return error;
        }

        var lines = await File.ReadAllLinesAsync(fullPath, cancellationToken);
        var first = Math.Max(1, startLine);
        var count = Math.Clamp(lineCount, 1, MaxReadLines);
        if (lines.Length == 0)
        {
            return $"{path}: (arquivo vazio)";
        }

        if (first > lines.Length)
        {
            return $"Erro: {path} tem {lines.Length} linhas; startLine {first} está além do fim.";
        }

        var last = Math.Min(lines.Length, first + count - 1);
        var builder = new StringBuilder($"{path} (linhas {first}-{last} de {lines.Length})\n");
        for (var i = first; i <= last; i++)
        {
            builder.Append(i).Append('\t').Append(lines[i - 1]).Append('\n');
        }

        logger.LogDebug("read_file {Path} {First}-{Last}.", path, first, last);
        return builder.ToString();
    }

    private async Task<string> SearchFiles(
        [Description("Expressão regular .NET procurada em cada linha.")] string pattern,
        [Description("Pasta relativa à raiz onde procurar. Vazio para todo o repositório.")] string directory = "",
        [Description("Filtro de nome de arquivo, como *.cs ou *.ts. Padrão: todos.")] string fileFilter = "*",
        [Description("Ignorar maiúsculas e minúsculas.")] bool ignoreCase = false,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolve(directory, out var start, out var error))
        {
            return error;
        }

        Regex regex;
        try
        {
            regex = new Regex(pattern, ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None, TimeSpan.FromSeconds(1));
        }
        catch (ArgumentException exception)
        {
            return $"Erro: expressão regular inválida: {exception.Message}";
        }

        var matches = new List<string>();
        foreach (var file in EnumerateFiles(start, string.IsNullOrWhiteSpace(fileFilter) ? "*" : fileFilter))
        {
            if (new FileInfo(file).Length > MaxFileBytes || IsBinary(file))
            {
                continue;
            }

            var lineNumber = 0;
            foreach (var line in await File.ReadAllLinesAsync(file, cancellationToken))
            {
                lineNumber++;
                if (!SafeIsMatch(regex, line))
                {
                    continue;
                }

                var text = line.Trim();
                matches.Add($"{Relative(file)}:{lineNumber}: {(text.Length > 300 ? text[..300] + "..." : text)}");
                if (matches.Count >= MaxSearchMatches)
                {
                    return string.Join('\n', matches) + $"\n[... busca cortada em {MaxSearchMatches} resultados; refine a expressão ou a pasta ...]";
                }
            }
        }

        logger.LogDebug("search_files \"{Pattern}\": {Count} resultados.", pattern, matches.Count);
        return matches.Count == 0 ? "Nenhum resultado." : string.Join('\n', matches);
    }

    private async Task<string> WriteFile(
        [Description("Caminho relativo à raiz do repositório.")] string path,
        [Description("Conteúdo completo do arquivo.")] string content,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveWritable(path, out var fullPath, out var error))
        {
            return error;
        }

        var existed = File.Exists(fullPath);
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        if (existed)
        {
            // Preserva a convenção do arquivo, para o diff mostrar só o que mudou.
            var original = await File.ReadAllBytesAsync(fullPath, cancellationToken);
            encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: original is [0xEF, 0xBB, 0xBF, ..]);
            content = MatchLineEndings(content, Encoding.UTF8.GetString(original));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllTextAsync(fullPath, content, encoding, cancellationToken);
        logger.LogInformation("write_file {Path} ({Action}).", path, existed ? "substituído" : "criado");
        return $"{path} {(existed ? "substituído" : "criado")}.";
    }

    private async Task<string> EditFile(
        [Description("Caminho relativo à raiz do repositório.")] string path,
        [Description("Trecho exato a substituir, incluindo espaços e indentação.")] string oldText,
        [Description("Novo trecho.")] string newText,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveWritable(path, out var fullPath, out var error))
        {
            return error;
        }

        if (!File.Exists(fullPath))
        {
            return $"Erro: {path} não existe. Para criar um arquivo, use write_file.";
        }

        if (string.IsNullOrEmpty(oldText))
        {
            return "Erro: oldText não pode ser vazio.";
        }

        var bytes = await File.ReadAllBytesAsync(fullPath, cancellationToken);
        var hasBom = bytes is [0xEF, 0xBB, 0xBF, ..];
        var current = new UTF8Encoding(hasBom).GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));
        var target = MatchLineEndings(oldText, current);
        var replacement = MatchLineEndings(newText, current);

        var occurrences = CountOccurrences(current, target);
        if (occurrences != 1)
        {
            return occurrences == 0
                ? $"Erro: o trecho não foi encontrado em {path}. Leia o arquivo de novo e copie o trecho exato."
                : $"Erro: o trecho aparece {occurrences} vezes em {path}. Inclua linhas vizinhas para torná-lo único.";
        }

        await File.WriteAllTextAsync(fullPath, current.Replace(target, replacement, StringComparison.Ordinal), new UTF8Encoding(hasBom), cancellationToken);
        logger.LogInformation("edit_file {Path}.", path);
        return $"{path} alterado.";
    }

    private string DeleteFile([Description("Caminho relativo à raiz do repositório.")] string path)
    {
        if (!TryResolveWritable(path, out var fullPath, out var error))
        {
            return error;
        }

        if (!File.Exists(fullPath))
        {
            return $"Erro: {path} não existe.";
        }

        File.Delete(fullPath);
        logger.LogInformation("delete_file {Path}.", path);
        return $"{path} removido.";
    }

    private async Task<string> RunCommand(
        [Description("Nome do comando declarado pelo projeto, como build ou test.")] string name,
        CancellationToken cancellationToken = default)
    {
        if (!commands.TryGetValue(name, out var commandLine))
        {
            return $"Erro: o projeto não declara o comando \"{name}\". Disponíveis: {DescribeCommands()}.";
        }

        var result = await commandRunner.RunShellAsync(commandLine, _root, cancellationToken);
        var output = result.Output.Length > MaxCommandOutputChars
            ? "[... início omitido ...]\n" + result.Output[^MaxCommandOutputChars..]
            : result.Output;

        return $"""
            Comando: {commandLine}
            Resultado: {(result.Succeeded ? "sucesso" : result.TimedOut ? "tempo esgotado" : "falha")} (código {result.ExitCode})
            Saída:
            {output}
            """;
    }

    private Task<string> GetDiff(CancellationToken cancellationToken = default) =>
        workspaceManager.GetDiffAsync(workspace, cancellationToken);

    private string DescribeCommands() =>
        commands.Count == 0 ? "nenhum" : string.Join(", ", commands.Select(command => $"{command.Key} ({command.Value})"));

    private bool TryResolve(string relativePath, out string fullPath, out string error)
    {
        var normalized = (relativePath ?? string.Empty).Trim().Replace('\\', '/').TrimStart('/');
        fullPath = Path.GetFullPath(Path.Combine(_root, normalized));
        error = string.Empty;

        var inside = fullPath.Equals(_root, StringComparison.OrdinalIgnoreCase)
            || fullPath.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        if (!inside)
        {
            error = $"Erro: \"{relativePath}\" está fora do repositório. Use caminhos relativos à raiz.";
            return false;
        }

        if (IsUnder(fullPath, ".git"))
        {
            error = "Erro: a pasta .git não pode ser acessada.";
            return false;
        }

        return true;
    }

    private bool TryResolveFile(string relativePath, out string fullPath, out string error)
    {
        if (!TryResolve(relativePath, out fullPath, out error))
        {
            return false;
        }

        if (!File.Exists(fullPath))
        {
            error = $"Erro: o arquivo \"{relativePath}\" não existe.";
            return false;
        }

        var size = new FileInfo(fullPath).Length;
        if (size > MaxFileBytes)
        {
            error = $"Erro: \"{relativePath}\" tem {size / 1000} KB; o limite de leitura é {MaxFileBytes / 1000} KB.";
            return false;
        }

        if (IsBinary(fullPath))
        {
            error = $"Erro: \"{relativePath}\" é um arquivo binário.";
            return false;
        }

        return true;
    }

    private bool TryResolveWritable(string relativePath, out string fullPath, out string error)
    {
        if (!TryResolve(relativePath, out fullPath, out error))
        {
            return false;
        }

        if (Directory.Exists(fullPath) || fullPath.Equals(_root, StringComparison.OrdinalIgnoreCase))
        {
            error = $"Erro: \"{relativePath}\" é uma pasta, não um arquivo.";
            return false;
        }

        var resolved = fullPath;
        if (ProtectedDirectories.Any(directory => IsUnder(resolved, directory)))
        {
            error = $"Erro: \"{relativePath}\" fica numa pasta protegida ({string.Join(", ", ProtectedDirectories)}). As regras do projeto não podem ser alteradas pela squad.";
            return false;
        }

        return true;
    }

    private bool IsUnder(string fullPath, string topLevelDirectory)
    {
        var protectedPath = Path.Combine(_root, topLevelDirectory);
        return fullPath.Equals(protectedPath, StringComparison.OrdinalIgnoreCase)
            || fullPath.StartsWith(protectedPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private IEnumerable<string> EnumerateFiles(string directory, string filter)
    {
        foreach (var file in Directory.EnumerateFiles(directory, filter))
        {
            yield return file;
        }

        foreach (var child in Directory.EnumerateDirectories(directory))
        {
            if (IgnoredDirectories.Contains(Path.GetFileName(child)))
            {
                continue;
            }

            foreach (var file in EnumerateFiles(child, filter))
            {
                yield return file;
            }
        }
    }

    private string Relative(string fullPath) => Path.GetRelativePath(_root, fullPath).Replace('\\', '/');

    private static bool IsBinary(string path)
    {
        Span<byte> buffer = stackalloc byte[8000];
        using var stream = File.OpenRead(path);
        var read = stream.Read(buffer);
        return buffer[..read].Contains((byte)0);
    }

    private static bool SafeIsMatch(Regex regex, string line)
    {
        try
        {
            return regex.IsMatch(line);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    /// <summary>Usa o fim de linha do arquivo existente (CRLF ou LF) no texto do agente.</summary>
    private static string MatchLineEndings(string text, string reference)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        return reference.Contains("\r\n", StringComparison.Ordinal) ? normalized.Replace("\n", "\r\n", StringComparison.Ordinal) : normalized;
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
