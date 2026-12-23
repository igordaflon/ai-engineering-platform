namespace AIEngineeringPlatform.Core.Integrations;

/// <summary>Card da demanda no gerenciador de tarefas (Jira).</summary>
/// <param name="Key">Chave do card, como KAN-12.</param>
/// <param name="Description">Descrição convertida em texto, com a marcação de títulos e listas em Markdown.</param>
/// <param name="AcceptanceCriteria">Critérios de aceite encontrados na descrição. Vazio quando ela não os traz.</param>
/// <param name="Status">Status atual do card.</param>
/// <param name="Url">Endereço do card, para links no PR.</param>
public sealed record WorkItem(
    string Key,
    string Title,
    string Description,
    IReadOnlyList<string> AcceptanceCriteria,
    string Status,
    string Url)
{
    /// <summary>Chave do projeto: KAN em KAN-12.</summary>
    public string ProjectKey => Key[..Math.Max(0, Key.LastIndexOf('-'))];
}

/// <summary>Leitura e atualização de cards. A implementação atual é o Jira Cloud.</summary>
public interface IWorkItemTracker
{
    /// <exception cref="IntegrationException">Card inexistente, sem permissão ou configuração ausente.</exception>
    Task<WorkItem> GetAsync(string key, CancellationToken cancellationToken);

    /// <summary>Cards dos projetos informados que estão no status, na ordem do quadro.</summary>
    /// <param name="projectKeys">Chaves dos projetos, como KAN.</param>
    Task<IReadOnlyList<WorkItem>> SearchByStatusAsync(
        IReadOnlyCollection<string> projectKeys, string status, int maxResults, CancellationToken cancellationToken);

    /// <summary>
    /// Confere, antes de a squad trabalhar, que o card pode ir para o status de validação
    /// (configurado em Jira:ReviewStatus). Evita gastar a execução inteira e falhar só no final.
    /// </summary>
    Task EnsureCanMoveToReviewAsync(string key, CancellationToken cancellationToken);

    /// <summary>Move o card para o status de validação. Não faz nada se ele já estiver lá.</summary>
    /// <returns>O nome do status em que o card ficou.</returns>
    Task<string> MoveToReviewAsync(string key, CancellationToken cancellationToken);

    /// <summary>Move o card para o status informado. Não faz nada se ele já estiver lá.</summary>
    /// <param name="setting">Configuração de onde veio o status, citada na mensagem de erro (Automation:FailureStatus).</param>
    /// <returns>O nome do status em que o card ficou.</returns>
    Task<string> MoveToAsync(string key, string status, string setting, CancellationToken cancellationToken);

    /// <summary>Comenta no card.</summary>
    Task AddCommentAsync(string key, WorkItemComment comment, CancellationToken cancellationToken);
}

/// <summary>Comentário de um card: um parágrafo, terminado por um link opcional, e uma seção em lista opcional.</summary>
/// <param name="Text">Texto do parágrafo, antes do link.</param>
/// <param name="LinkText">Texto do link. Sem ele ou sem <paramref name="LinkUrl"/>, o parágrafo fica sem link.</param>
/// <param name="SectionTitle">Título da seção em lista, como "Consumo da execução".</param>
/// <param name="SectionItems">Itens da seção. Vazia ou nula, a seção não aparece.</param>
public sealed record WorkItemComment(
    string Text,
    string? LinkText = null,
    string? LinkUrl = null,
    string? SectionTitle = null,
    IReadOnlyList<string>? SectionItems = null);

/// <summary>Falha de uma integração externa (Jira, GitHub). A mensagem é adequada para ser exibida ao usuário.</summary>
public sealed class IntegrationException(string message, Exception? innerException = null) : Exception(message, innerException);
