using AIEngineeringPlatform.Core.FeatureDelivery;

namespace AIEngineeringPlatform.Infrastructure.AI.Demo;

internal static class DemoText
{
    /// <summary>Prefixo presente no resumo de toda resposta simulada.</summary>
    public const string SimulatedPrefix = "[SIMULADO]";

    public static IReadOnlyList<RequirementItem> Number(string prefix, IEnumerable<string> descriptions) =>
        [.. descriptions.Select((description, index) => new RequirementItem($"{prefix}-{index + 1:00}", description))];

    public static IReadOnlyList<string> Ids(IEnumerable<RequirementItem> items) => [.. items.Select(item => item.Id)];

    /// <summary>Falha de forma explícita quando a etapa anterior não chegou ao agente.</summary>
    public static T Require<T>(T? previousResult, string agentId) where T : class =>
        previousResult ?? throw new InvalidOperationException($"O contexto recebido não contém o resultado do agente {agentId}.");
}
