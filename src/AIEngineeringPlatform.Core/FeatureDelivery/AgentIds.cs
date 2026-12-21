namespace AIEngineeringPlatform.Core.FeatureDelivery;

/// <summary>Identificadores dos agentes. São também as chaves usadas em "AI:Agents" na configuração.</summary>
public static class AgentIds
{
    public const string Requirements = "Requirements";
    public const string Architecture = "Architecture";
    public const string Developer = "Developer";
    public const string QA = "QA";
    public const string CodeReviewer = "CodeReviewer";

    /// <summary>Todos os agentes, na ordem do workflow Software Feature Delivery.</summary>
    public static IReadOnlyList<string> All { get; } = [Requirements, Architecture, Developer, QA, CodeReviewer];
}

/// <summary>
/// Identificadores das etapas, gravados no histórico. Uma etapa é a execução de um agente em um ponto do
/// workflow (o Developer atua na implementação e na correção) ou uma verificação feita pela plataforma.
/// </summary>
public static class StepIds
{
    /// <summary>Etapa da plataforma, sem agente: executa build e testes na cópia de trabalho.</summary>
    public const string Verification = "Verification";

    /// <summary>Etapa da plataforma, sem agente: envia a branch, abre o PR e move o card.</summary>
    public const string Publication = "Publication";

    public const string Correction = AgentIds.Developer + ".Correction";
    public const string FinalVerification = Verification + ".Final";
    public const string FinalReview = AgentIds.CodeReviewer + ".Final";

    /// <summary>O agente ou etapa de origem: "Developer.Correction" vira "Developer".</summary>
    public static string BaseId(string stepId) => stepId.Split('.')[0];

    public static bool IsFinalRound(string stepId) => stepId.EndsWith(".Final", StringComparison.Ordinal)
        || stepId.EndsWith(".Correction", StringComparison.Ordinal);
}
