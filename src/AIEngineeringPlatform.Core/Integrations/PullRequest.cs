using AIEngineeringPlatform.Core.Workspaces;

namespace AIEngineeringPlatform.Core.Integrations;

/// <summary>Pull request a abrir com a branch da execução.</summary>
/// <param name="IsDraft">Rascunho: a revisão da squad terminou pedindo ajustes.</param>
public sealed record PullRequestDraft(string Title, string Body, bool IsDraft);

/// <param name="IsDraft">
/// Se o PR ficou como rascunho. Pode ser falso mesmo quando foi pedido: alguns planos do GitHub não
/// permitem rascunho em repositórios privados, e então o PR é aberto normalmente, com aviso no título.
/// </param>
public sealed record PullRequestInfo(int Number, string Url, bool IsDraft);

/// <summary>Publica a branch da execução e abre o pull request. A implementação atual é o GitHub.</summary>
public interface IPullRequestPublisher
{
    /// <summary>
    /// Confere, antes de a squad trabalhar, que há credencial e acesso ao repositório de destino.
    /// </summary>
    /// <param name="repository">Repositório informado em --repo: pasta local ou URL.</param>
    /// <exception cref="IntegrationException">Token ausente, repositório não identificado ou sem acesso.</exception>
    Task EnsureReadyAsync(string repository, CancellationToken cancellationToken);

    /// <summary>Envia a branch da cópia de trabalho e abre o PR contra a branch de origem.</summary>
    Task<PullRequestInfo> PublishAsync(RepositoryWorkspace workspace, PullRequestDraft pullRequest, CancellationToken cancellationToken);
}
