namespace AIEngineeringPlatform.Infrastructure.Integrations.GitHub;

/// <summary>Configuração do GitHub (seção "GitHub").</summary>
internal sealed class GitHubOptions
{
    public const string SectionName = "GitHub";

    /// <summary>
    /// Token fine-grained com acesso ao repositório e as permissões Contents e Pull requests (Read and write).
    /// Vazio usa a variável GITHUB_TOKEN. Nunca coloque o token no appsettings.json.
    /// </summary>
    public string? Token { get; set; }

    /// <summary>
    /// Repositório de destino, como "dono/nome". Vazio deduz pelo --repo: a URL informada, ou o remote
    /// "origin" da pasta local.
    /// </summary>
    public string? Repository { get; set; }

    public string? ResolveToken() =>
        !string.IsNullOrWhiteSpace(Token) ? Token.Trim()
        : Environment.GetEnvironmentVariable("GITHUB_TOKEN") is { Length: > 0 } token ? token.Trim()
        : null;
}
