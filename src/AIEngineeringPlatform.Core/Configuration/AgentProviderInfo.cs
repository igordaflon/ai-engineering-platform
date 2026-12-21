namespace AIEngineeringPlatform.Core.Configuration;

/// <summary>
/// Provedor e modelo efetivamente resolvidos para um agente.
/// <see cref="IsSimulated"/> é declarado pelo provedor, nunca pela resposta do modelo.
/// </summary>
public sealed record AgentProviderInfo(string Provider, string Model, bool IsSimulated);
