using System.ComponentModel;

namespace AIEngineeringPlatform.Core.FeatureDelivery;

/// <summary>
/// O que a squad sabe sobre o repositório alvo. A constitution é do time do projeto e tem precedência
/// sobre o perfil de stack, que é mantido pela plataforma.
/// Os parâmetros são opcionais porque campos nulos não são serializados (<see cref="FeatureDeliveryJson"/>).
/// </summary>
[Description("Diretrizes do projeto alvo. A constitution tem precedência sobre o perfil de stack.")]
public sealed record ProjectContext(
    [property: Description("Constitution do repositório alvo (.squad/constitution.md), escrita pelo time do projeto.")]
    string? Constitution = null,
    [property: Description("Nome do perfil de stack declarado na constitution, como dotnet.")]
    string? StackProfileName = null,
    [property: Description("Conteúdo do perfil de stack: comandos, convenções e checklist de revisão.")]
    string? StackProfile = null,
    [property: Description("Comandos que podem ser executados no repositório, por nome (build, test...).")]
    IReadOnlyDictionary<string, string>? Commands = null);

/// <summary>Lê a constitution e o perfil de stack de um repositório.</summary>
public interface IProjectContextLoader
{
    /// <exception cref="InvalidOperationException">O perfil declarado na constitution não existe.</exception>
    Task<ProjectContext> LoadAsync(string repositoryPath, CancellationToken cancellationToken);
}
