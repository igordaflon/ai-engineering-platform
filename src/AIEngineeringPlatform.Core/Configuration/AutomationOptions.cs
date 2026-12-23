using System.Text.RegularExpressions;

namespace AIEngineeringPlatform.Core.Configuration;

/// <summary>
/// Automação pelo quadro do Jira (seção "Automation"): o comando serve pega os cards de
/// <see cref="ReadyStatus"/>, um por vez, e os entrega à squad.
/// </summary>
public sealed partial class AutomationOptions
{
    public const string SectionName = "Automation";

    /// <summary>Coluna de onde a squad pega os cards.</summary>
    public string ReadyStatus { get; set; } = "Pronto para IA";

    /// <summary>
    /// Coluna em que a PO ou o Tech Lead colocam o card para gerar a spec. Só gera o rascunho, sem escrever
    /// código: o desenvolvimento só começa depois das assinaturas, pelo painel.
    /// </summary>
    public string SpecRequestStatus { get; set; } = "Gerar spec";

    /// <summary>Status do card enquanto a spec é escrita, esclarecida e revisada.</summary>
    public string SpecInProgressStatus { get; set; } = "Em especificação";

    /// <summary>Status do card quando a spec passou no quality e aguarda as assinaturas.</summary>
    public string AwaitingApprovalStatus { get; set; } = "Aguardando aprovação";

    /// <summary>Status do card quando todas as assinaturas foram dadas e falta o Tech Lead iniciar.</summary>
    public string ApprovedStatus { get; set; } = "Aprovada";

    /// <summary>Status do card enquanto a squad trabalha nele. Tirar o card da fila evita que ele seja pego de novo.</summary>
    public string InProgressStatus { get; set; } = "Em desenvolvimento";

    /// <summary>Status do card quando a execução falha ou termina sem alterações.</summary>
    public string FailureStatus { get; set; } = "Falha na IA";

    /// <summary>Intervalo entre as consultas ao Jira quando a fila está vazia.</summary>
    public int PollIntervalSeconds { get; set; } = 30;

    /// <summary>Repositório de cada projeto do Jira: chave do projeto (KAN) para a pasta ou URL do repositório.</summary>
    public Dictionary<string, string> Repositories { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Endereço do painel para os comentários do card. Vazio, o comentário não traz link.</summary>
    public string? DashboardUrl { get; set; }

    /// <returns>Os problemas da configuração, em texto para o usuário. Vazia quando a automação pode rodar.</returns>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Repositories.Count == 0)
        {
            errors.Add("Configure Automation:Repositories com o repositório de cada projeto do Jira, como \"KAN\": \"https://github.com/dono/repo.git\".");
        }

        foreach (var (project, repository) in Repositories)
        {
            if (!ProjectKeyPattern().IsMatch(project))
            {
                errors.Add($"Automation:Repositories: \"{project}\" não é uma chave de projeto do Jira (como KAN).");
            }

            if (string.IsNullOrWhiteSpace(repository))
            {
                errors.Add($"Automation:Repositories:{project} está vazio.");
            }
        }

        foreach (var (name, value) in new[]
        {
            (nameof(ReadyStatus), ReadyStatus), (nameof(InProgressStatus), InProgressStatus), (nameof(FailureStatus), FailureStatus),
            (nameof(SpecRequestStatus), SpecRequestStatus), (nameof(SpecInProgressStatus), SpecInProgressStatus),
            (nameof(AwaitingApprovalStatus), AwaitingApprovalStatus), (nameof(ApprovedStatus), ApprovedStatus),
        })
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                errors.Add($"Automation:{name} não pode ficar vazio.");
            }
        }

        if (PollIntervalSeconds < 5)
        {
            errors.Add("Automation:PollIntervalSeconds deve ser de pelo menos 5 segundos.");
        }

        return errors;
    }

    [GeneratedRegex("^[A-Z][A-Z0-9_]+$", RegexOptions.IgnoreCase)]
    private static partial Regex ProjectKeyPattern();
}
