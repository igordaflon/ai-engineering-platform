using AIEngineeringPlatform.Core.Workspaces;
using AIEngineeringPlatform.Infrastructure.Projects;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Infrastructure.Workspaces;

/// <summary>
/// Cópia de trabalho com o git instalado na máquina. Cada execução clona o repositório numa pasta
/// própria, então o repositório de origem nunca é alterado diretamente.
/// </summary>
internal sealed class GitWorkspaceManager(IOptions<SquadOptions> options, ILogger<GitWorkspaceManager> logger)
    : IWorkspaceManager
{
    private const int MaxDiffChars = 80_000;

    public async Task<RepositoryWorkspace> CreateAsync(
        string repository, string branchName, CancellationToken cancellationToken)
    {
        var parent = options.Value.ResolveWorkspacesPath();
        Directory.CreateDirectory(parent);
        var root = Path.Combine(parent, $"{DateTime.Now:yyyyMMdd-HHmmss}-{branchName.Split('/')[^1]}");

        logger.LogInformation("Clonando {Repository} em {Workspace}.", repository, root);
        await GitCli.RunAsync(parent, cancellationToken, "clone", "--quiet", repository, root);

        var baseBranch = (await GitCli.RunAsync(root, cancellationToken, "rev-parse", "--abbrev-ref", "HEAD")).Trim();
        await GitCli.RunAsync(root, cancellationToken, "checkout", "--quiet", "-b", branchName);

        return new RepositoryWorkspace(repository, root, baseBranch, branchName);
    }

    public async Task<IReadOnlyList<FileChange>> GetChangesAsync(
        RepositoryWorkspace workspace, CancellationToken cancellationToken)
    {
        await StageAllAsync(workspace, cancellationToken);
        var output = await GitCli.RunAsync(workspace.RootPath, cancellationToken, "diff", "--cached", "--name-status", "-M");

        return output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('\t'))
            .Where(parts => parts.Length >= 2)
            .Select(parts => new FileChange(parts[^1], parts[0][0] switch
            {
                'A' => FileChangeKind.Added,
                'D' => FileChangeKind.Deleted,
                'R' => FileChangeKind.Renamed,
                _ => FileChangeKind.Modified,
            }))
            .ToList();
    }

    public async Task<string> GetDiffAsync(RepositoryWorkspace workspace, CancellationToken cancellationToken)
    {
        await StageAllAsync(workspace, cancellationToken);
        var stat = await GitCli.RunAsync(workspace.RootPath, cancellationToken, "diff", "--cached", "--stat");
        if (string.IsNullOrWhiteSpace(stat))
        {
            return "Nenhuma alteração em relação ao último commit.";
        }

        var diff = await GitCli.RunAsync(workspace.RootPath, cancellationToken, "diff", "--cached");
        if (diff.Length > MaxDiffChars)
        {
            diff = diff[..MaxDiffChars]
                + $"{Environment.NewLine}[... diff cortado em {MaxDiffChars} caracteres; use read_file para ver os arquivos ...]";
        }

        return stat + Environment.NewLine + diff;
    }

    public async Task<string?> CommitAsync(RepositoryWorkspace workspace, string message, CancellationToken cancellationToken)
    {
        if ((await GetChangesAsync(workspace, cancellationToken)).Count == 0)
        {
            return null;
        }

        await GitCli.RunAsync(
            workspace.RootPath, cancellationToken,
            "-c", $"user.name={options.Value.GitAuthorName}",
            "-c", $"user.email={options.Value.GitAuthorEmail}",
            "commit", "--quiet", "-m", message);

        return (await GitCli.RunAsync(workspace.RootPath, cancellationToken, "rev-parse", "HEAD")).Trim();
    }

    /// <summary>
    /// Saídas de build que nunca entram no commit, mesmo que o repositório não tenha .gitignore para elas:
    /// a verificação compila e testa dentro da cópia de trabalho.
    /// </summary>
    private static readonly string[] BuildOutputExcludes =
        [":(exclude,glob)**/bin/**", ":(exclude,glob)**/obj/**", ":(exclude,glob)**/node_modules/**", ":(exclude,glob)**/TestResults/**"];

    // O índice é usado para que arquivos novos apareçam no diff; o commit usa o mesmo índice.
    private static Task StageAllAsync(RepositoryWorkspace workspace, CancellationToken cancellationToken) =>
        GitCli.RunAsync(workspace.RootPath, cancellationToken, ["add", "--all", "--", ".", .. BuildOutputExcludes]);
}
