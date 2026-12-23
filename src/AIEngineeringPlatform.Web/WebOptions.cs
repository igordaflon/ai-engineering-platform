namespace AIEngineeringPlatform.Web;

/// <summary>Configuração do painel (seção "Web").</summary>
internal sealed class WebOptions
{
    public const string SectionName = "Web";

    /// <summary>
    /// Liga a esteira da spec e o desenvolvimento junto com o painel. Desligada, o painel só mostra e registra
    /// decisões: útil para olhar o histórico sem que nada saia do lugar no Jira.
    /// </summary>
    public bool EnableAutomation { get; set; } = true;

    /// <summary>
    /// Deixa a visão geral aberta sem login, para uma TV na sala da squad. Ela mostra títulos de demandas e erros:
    /// só ligue numa rede confiável. As specs e as assinaturas continuam exigindo login.
    /// </summary>
    public bool AllowAnonymousOverview { get; set; }
}
