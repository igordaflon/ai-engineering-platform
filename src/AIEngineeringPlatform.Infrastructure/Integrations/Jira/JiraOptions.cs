namespace AIEngineeringPlatform.Infrastructure.Integrations.Jira;

/// <summary>Configuração do Jira Cloud (seção "Jira").</summary>
internal sealed class JiraOptions
{
    public const string SectionName = "Jira";

    /// <summary>Endereço do site, como https://empresa.atlassian.net.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>E-mail da conta Atlassian dona do token. Vazio usa a variável JIRA_EMAIL.</summary>
    public string? Email { get; set; }

    /// <summary>
    /// Token de API (id.atlassian.com, Security, API tokens). Use User Secrets ou variável de ambiente,
    /// nunca o appsettings.json. Vazio usa a variável JIRA_API_TOKEN.
    /// </summary>
    public string? ApiToken { get; set; }

    /// <summary>Status para onde o card vai depois que o pull request é aberto.</summary>
    public string ReviewStatus { get; set; } = "Aguardando validação";

    public string? ResolveEmail() => Coalesce(Email, Environment.GetEnvironmentVariable("JIRA_EMAIL"));

    public string? ResolveApiToken() => Coalesce(ApiToken, Environment.GetEnvironmentVariable("JIRA_API_TOKEN"));

    private static string? Coalesce(string? configured, string? environment) =>
        !string.IsNullOrWhiteSpace(configured) ? configured.Trim()
        : !string.IsNullOrWhiteSpace(environment) ? environment.Trim()
        : null;
}
