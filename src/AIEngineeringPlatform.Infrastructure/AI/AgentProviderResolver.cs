using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.FeatureDelivery;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Infrastructure.AI;

/// <summary>Resolve, a partir da configuração, o provedor e o modelo de cada agente.</summary>
internal sealed class AgentProviderResolver
{
    private readonly AiOptions _options;
    private readonly Dictionary<string, IAiProvider> _providers;

    public AgentProviderResolver(IOptions<AiOptions> options, IEnumerable<IAiProvider> providers)
    {
        _options = options.Value;
        _providers = providers.ToDictionary(provider => provider.Name, StringComparer.OrdinalIgnoreCase);
        Validate();
    }

    public AgentProviderInfo GetInfo(string agentId)
    {
        var provider = _providers[GetProviderName(agentId)];
        return new AgentProviderInfo(provider.Name, GetModel(agentId), provider.IsSimulated);
    }

    public IChatClient CreateChatClient(string agentId) =>
        _providers[GetProviderName(agentId)].CreateChatClient(agentId, GetModel(agentId));

    private void Validate()
    {
        var available = string.Join(", ", _providers.Keys);
        var errors = _options.Agents.Keys
            .Where(agentId => !AgentIds.All.Contains(agentId, StringComparer.OrdinalIgnoreCase))
            .Select(agentId => $"AI:Agents:{agentId} não corresponde a um agente. Agentes: {string.Join(", ", AgentIds.All)}.")
            .Concat(AgentIds.All
                .Where(agentId => !_providers.ContainsKey(GetProviderName(agentId)))
                .Select(agentId => $"O agente {agentId} usa o provedor \"{GetProviderName(agentId)}\", que não existe. Provedores: {available}."))
            .ToList();

        if (errors.Count > 0)
        {
            throw new PlatformConfigurationException(string.Join(Environment.NewLine, errors));
        }
    }

    private string GetProviderName(string agentId) =>
        _options.Agents.GetValueOrDefault(agentId)?.Provider is { Length: > 0 } provider
            ? provider
            : _options.DefaultProvider;

    private string GetModel(string agentId) =>
        _options.Agents.GetValueOrDefault(agentId)?.Model is { Length: > 0 } model
            ? model
            : _providers[GetProviderName(agentId)].DefaultModel;
}
