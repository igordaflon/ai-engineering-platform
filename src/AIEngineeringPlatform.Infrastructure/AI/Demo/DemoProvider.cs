using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Infrastructure.AI.Demo;

/// <summary>Provedor local que simula os agentes, sem chamadas externas, chaves ou custos.</summary>
internal sealed class DemoProvider(IOptions<DemoOptions> options) : IAiProvider
{
    public string Name => "Demo";

    public bool IsSimulated => true;

    public string DefaultModel => "demo";

    public IChatClient CreateChatClient(string agentId, string model) =>
        new DemoChatClient(agentId, model, options.Value);
}
