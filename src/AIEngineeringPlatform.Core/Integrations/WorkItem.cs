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
    string Url);

/// <summary>Leitura e atualização de cards. A implementação atual é o Jira Cloud.</summary>
public interface IWorkItemTracker
{
    /// <exception cref="IntegrationException">Card inexistente, sem permissão ou configuração ausente.</exception>
    Task<WorkItem> GetAsync(string key, CancellationToken cancellationToken);

    /// <summary>
    /// Confere, antes de a squad trabalhar, que o card pode ir para o status de validação
    /// (configurado em Jira:ReviewStatus). Evita gastar a execução inteira e falhar só no final.
    /// </summary>
    Task EnsureCanMoveToReviewAsync(string key, CancellationToken cancellationToken);

    /// <summary>Move o card para o status de validação. Não faz nada se ele já estiver lá.</summary>
    /// <returns>O nome do status em que o card ficou.</returns>
    Task<string> MoveToReviewAsync(string key, CancellationToken cancellationToken);

    /// <summary>Comenta no card.</summary>
    Task AddCommentAsync(string key, WorkItemComment comment, CancellationToken cancellationToken);
}

/// <summary>Comentário de um card: um parágrafo terminado por um link e, opcionalmente, uma seção em lista.</summary>
/// <param name="Text">Texto do parágrafo, antes do link.</param>
/// <param name="SectionTitle">Título da seção em lista, como "Consumo da execução".</param>
/// <param name="SectionItems">Itens da seção. Vazia ou nula, a seção não aparece.</param>
public sealed record WorkItemComment(
    string Text,
    string LinkText,
    string LinkUrl,
    string? SectionTitle = null,
    IReadOnlyList<string>? SectionItems = null);

/// <summary>Falha de uma integração externa (Jira, GitHub). A mensagem é adequada para ser exibida ao usuário.</summary>
public sealed class IntegrationException(string message, Exception? innerException = null) : Exception(message, innerException);
