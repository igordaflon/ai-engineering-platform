namespace AIEngineeringPlatform.Core.FeatureDelivery;

/// <summary>Identificadores dos agentes. São também as chaves usadas em "AI:Agents" na configuração.</summary>
public static class AgentIds
{
    public const string Requirements = "Requirements";
    public const string Architecture = "Architecture";
    public const string Developer = "Developer";
    public const string QA = "QA";
    public const string CodeReviewer = "CodeReviewer";

    /// <summary>Gera o primeiro rascunho da spec a partir do card e do repositório.</summary>
    public const string SpecWriter = "SpecWriter";

    /// <summary>Incorpora respostas, achados do quality e rejeições numa nova revisão da spec.</summary>
    public const string SpecClarifier = "SpecClarifier";

    /// <summary>Avalia se a spec está pronta para ser assinada.</summary>
    public const string SpecQuality = "SpecQuality";

    /// <summary>Os agentes da spec, na ordem do fluxo.</summary>
    public static IReadOnlyList<string> Specification { get; } = [SpecWriter, SpecClarifier, SpecQuality];

    /// <summary>Os agentes do workflow Software Feature Delivery, na ordem.</summary>
    public static IReadOnlyList<string> Delivery { get; } = [Requirements, Architecture, Developer, QA, CodeReviewer];

    /// <summary>Todos os agentes: os da spec e depois os do desenvolvimento.</summary>
    public static IReadOnlyList<string> All { get; } = [.. Specification, .. Delivery];
}

/// <summary>
/// Identificadores das etapas, gravados no histórico. Uma etapa é a execução de um agente em um ponto do
/// workflow (o Developer atua na implementação e na correção) ou uma verificação feita pela plataforma.
/// </summary>
public static class StepIds
{
    /// <summary>
    /// Etapa da plataforma, sem agente: entrega ao workflow os requisitos da spec aprovada, no lugar do
    /// Requirements Agent. O que foi assinado não é reinterpretado por um modelo.
    /// </summary>
    public const string Specification = "Specification";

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
