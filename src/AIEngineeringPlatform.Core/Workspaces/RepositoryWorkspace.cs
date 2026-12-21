using System.ComponentModel;

namespace AIEngineeringPlatform.Core.Workspaces;

/// <summary>Cópia de trabalho isolada do repositório alvo, numa branch criada para a execução.</summary>
/// <param name="Repository">Origem informada: pasta local ou URL do repositório.</param>
/// <param name="RootPath">Pasta da cópia de trabalho. Todas as ferramentas dos agentes ficam restritas a ela.</param>
/// <param name="BaseBranch">Branch de onde a cópia partiu.</param>
/// <param name="BranchName">Branch criada para as alterações da squad.</param>
public sealed record RepositoryWorkspace(string Repository, string RootPath, string BaseBranch, string BranchName);

public enum FileChangeKind
{
    Added,
    Modified,
    Deleted,
    Renamed,
}

/// <summary>Arquivo alterado na cópia de trabalho, segundo o git.</summary>
public sealed record FileChange(
    [property: Description("Caminho relativo à raiz do repositório.")] string Path,
    FileChangeKind Kind);

/// <summary>Operações de git sobre a cópia de trabalho.</summary>
public interface IWorkspaceManager
{
    /// <summary>Clona o repositório numa pasta nova e cria a branch da execução.</summary>
    Task<RepositoryWorkspace> CreateAsync(string repository, string branchName, CancellationToken cancellationToken);

    /// <summary>Arquivos alterados em relação ao último commit, incluindo os novos.</summary>
    Task<IReadOnlyList<FileChange>> GetChangesAsync(RepositoryWorkspace workspace, CancellationToken cancellationToken);

    /// <summary>Diff das alterações em relação ao último commit, incluindo os arquivos novos.</summary>
    Task<string> GetDiffAsync(RepositoryWorkspace workspace, CancellationToken cancellationToken);

    /// <returns>O hash do commit, ou nulo quando não há alterações.</returns>
    Task<string?> CommitAsync(RepositoryWorkspace workspace, string message, CancellationToken cancellationToken);
}
