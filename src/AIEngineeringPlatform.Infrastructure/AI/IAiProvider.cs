using Microsoft.Extensions.AI;

namespace AIEngineeringPlatform.Infrastructure.AI;

/// <summary>
/// Ponto de extensão para provedores de IA. Só converte configuração em <see cref="IChatClient"/>;
/// mensagens, streaming e ferramentas são responsabilidade das abstrações oficiais.
/// </summary>
internal interface IAiProvider
{
    /// <summary>Nome usado em "Provider" na configuração.</summary>
    string Name { get; }

    bool IsSimulated { get; }

    /// <summary>Modelo usado pelos agentes que não definem "Model" na configuração.</summary>
    string DefaultModel { get; }

    /// <summary>
    /// Cria o cliente de um agente. Provedores reais devem reutilizar a mesma conexão entre chamadas;
    /// <paramref name="agentId"/> serve ao Demo, que precisa saber qual especialista simular.
    /// </summary>
    IChatClient CreateChatClient(string agentId, string model);
}
