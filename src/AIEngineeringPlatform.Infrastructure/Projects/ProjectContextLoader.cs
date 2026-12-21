using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Infrastructure.Projects;

/// <summary>
/// Lê a constitution do repositório alvo e o perfil de stack que ela declara em "stack:". Sem essa
/// declaração, a stack é deduzida pelos arquivos da raiz do repositório.
/// </summary>
internal sealed class ProjectContextLoader(IOptions<SquadOptions> options, ILogger<ProjectContextLoader> logger)
    : IProjectContextLoader
{
    /// <summary>Locais da constitution, em ordem de preferência.</summary>
    public static readonly IReadOnlyList<string> ConstitutionPaths = [".squad/constitution.md", "CONSTITUTION.md"];

    // Limite de segurança: o conteúdo vai inteiro no prompt de todas as etapas, e não é cortado.
    private const long MaxFileBytes = 200_000;

    // Arquivos que indicam a stack quando a constitution não a declara.
    private static readonly (string Pattern, string Profile)[] StackMarkers =
    [
        ("*.sln", "dotnet"), ("*.slnx", "dotnet"), ("*.csproj", "dotnet"),
        ("package.json", "node"),
        ("pom.xml", "java"), ("build.gradle", "java"), ("build.gradle.kts", "java"),
        ("pyproject.toml", "python"), ("requirements.txt", "python"),
        ("go.mod", "go"),
    ];

    public async Task<ProjectContext> LoadAsync(string repositoryPath, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(repositoryPath))
        {
            throw new InvalidOperationException($"O repositório {repositoryPath} não existe.");
        }

        var constitution = await ReadConstitutionAsync(repositoryPath, cancellationToken);
        var constitutionHeader = constitution is null ? new Dictionary<string, string>() : FrontMatter.Read(constitution);
        var declared = constitutionHeader.GetValueOrDefault("stack");
        var profileName = declared ?? DetectStack(repositoryPath);
        var profile = profileName is null ? null : await ReadProfileAsync(profileName, isDeclared: declared is not null, cancellationToken);
        var commands = ResolveCommands(profile is null ? null : FrontMatter.Read(profile), constitutionHeader);

        logger.LogInformation(
            "Projeto {Repository}: constitution {HasConstitution}, perfil {Profile}, comandos {Commands}.",
            repositoryPath, constitution is not null ? "encontrada" : "ausente", profile is null ? "nenhum" : profileName,
            commands.Count == 0 ? "nenhum" : string.Join(", ", commands.Keys));

        return new ProjectContext(constitution, profile is null ? null : profileName, profile, commands);
    }

    /// <summary>Nomes de comando aceitos. Outras chaves do cabeçalho nunca viram comando.</summary>
    public static readonly IReadOnlyList<string> CommandNames = ["build", "test", "lint", "format"];

    /// <summary>A constitution substitui os comandos do perfil, um a um.</summary>
    private static Dictionary<string, string> ResolveCommands(
        IReadOnlyDictionary<string, string>? profileHeader, IReadOnlyDictionary<string, string> constitutionHeader)
    {
        var commands = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in CommandNames)
        {
            if ((constitutionHeader.GetValueOrDefault(name) ?? profileHeader?.GetValueOrDefault(name)) is { Length: > 0 } command)
            {
                commands[name] = command;
            }
        }

        return commands;
    }

    private static async Task<string?> ReadConstitutionAsync(string repositoryPath, CancellationToken cancellationToken)
    {
        foreach (var relativePath in ConstitutionPaths)
        {
            var path = Path.Combine(repositoryPath, relativePath);
            if (File.Exists(path))
            {
                return await ReadLimitedAsync(path, cancellationToken);
            }
        }

        return null;
    }

    /// <param name="isDeclared">Um perfil declarado e inexistente é erro; um perfil deduzido apenas não é usado.</param>
    private async Task<string?> ReadProfileAsync(string profileName, bool isDeclared, CancellationToken cancellationToken)
    {
        var profilesPath = options.Value.ResolveProfilesPath();
        if (profileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || profileName.Contains(".."))
        {
            throw new InvalidOperationException($"Nome de perfil inválido na constitution: \"{profileName}\".");
        }

        var path = Path.Combine(profilesPath, $"{profileName}.md");
        if (File.Exists(path))
        {
            return await ReadLimitedAsync(path, cancellationToken);
        }

        if (isDeclared)
        {
            var available = Directory.Exists(profilesPath)
                ? string.Join(", ", Directory.EnumerateFiles(profilesPath, "*.md").Select(Path.GetFileNameWithoutExtension))
                : "nenhum";
            throw new InvalidOperationException(
                $"A constitution declara \"stack: {profileName}\", mas não há perfil com esse nome em {profilesPath}. Perfis: {available}.");
        }

        return null;
    }

    private static string? DetectStack(string repositoryPath) =>
        StackMarkers
            .Where(marker => Directory.EnumerateFiles(repositoryPath, marker.Pattern).Any()
                || Directory.EnumerateDirectories(repositoryPath)
                    .Where(directory => !Path.GetFileName(directory).StartsWith('.'))
                    .Any(directory => Directory.EnumerateFiles(directory, marker.Pattern).Any()))
            .Select(marker => marker.Profile)
            .FirstOrDefault();

    private static async Task<string> ReadLimitedAsync(string path, CancellationToken cancellationToken)
    {
        var size = new FileInfo(path).Length;
        if (size > MaxFileBytes)
        {
            throw new InvalidOperationException(
                $"{path} tem {size / 1000} KB; o limite é {MaxFileBytes / 1000} KB, porque o conteúdo vai inteiro para todos os agentes.");
        }

        return await File.ReadAllTextAsync(path, cancellationToken);
    }
}
