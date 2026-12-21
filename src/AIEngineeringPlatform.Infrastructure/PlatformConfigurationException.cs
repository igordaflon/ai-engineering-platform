namespace AIEngineeringPlatform.Infrastructure;

/// <summary>Configuração inválida. A mensagem é adequada para ser exibida ao usuário.</summary>
public sealed class PlatformConfigurationException(string message) : Exception(message);
