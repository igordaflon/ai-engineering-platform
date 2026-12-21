namespace AIEngineeringPlatform.Core.Configuration;

/// <summary>Configuração dos provedores de IA (seção "AI" do appsettings.json).</summary>
public sealed class AiOptions
{
    public const string SectionName = "AI";

    public string DefaultProvider { get; set; } = string.Empty;

    public Dictionary<string, AgentAiOptions> Agents { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Provedor e modelo de um agente. Sem <see cref="Provider"/>, vale o provedor padrão.</summary>
public sealed class AgentAiOptions
{
    public string? Provider { get; set; }

    public string? Model { get; set; }
}
