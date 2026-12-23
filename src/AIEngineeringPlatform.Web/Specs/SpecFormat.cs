using AIEngineeringPlatform.Core.Specifications;
using AIEngineeringPlatform.Web.Overview;

namespace AIEngineeringPlatform.Web.Specs;

/// <summary>Os textos e as cores com que o painel mostra a spec.</summary>
internal static class SpecFormat
{
    public static BadgeInfo Status(SpecificationStatus status) => status switch
    {
        SpecificationStatus.Drafting => new("Escrevendo a spec", "b-run"),
        SpecificationStatus.AwaitingAnswers => new("Aguardando respostas", "b-warn"),
        SpecificationStatus.Clarifying => new("Em clarify", "b-run"),
        SpecificationStatus.QualityReview => new("Em quality", "b-run"),
        SpecificationStatus.NeedsAttention => new("Precisa de atenção", "b-crit"),
        SpecificationStatus.AwaitingApproval => new("Aguardando assinaturas", "b-warn"),
        SpecificationStatus.Approved => new("Aprovada", "b-good"),
        SpecificationStatus.InDevelopment => new("Em desenvolvimento", "b-run"),
        SpecificationStatus.Failed => new("Falha do agente", "b-crit"),
        _ => new("Descartada", "b-mut"),
    };

    public static BadgeInfo Criticality(Criticality? criticality) => criticality switch
    {
        Core.Specifications.Criticality.Low => new("Criticidade baixa", "b-good"),
        Core.Specifications.Criticality.Medium => new("Criticidade média", "b-warn"),
        Core.Specifications.Criticality.High => new("Criticidade alta", "b-crit"),
        _ => new("Criticidade a definir", "b-mut"),
    };

    public static string CriticalityName(Criticality criticality) => criticality switch
    {
        Core.Specifications.Criticality.Low => "Baixa",
        Core.Specifications.Criticality.Medium => "Média",
        _ => "Alta",
    };

    public static string Severity(QualityFindingSeverity severity) =>
        severity == QualityFindingSeverity.Blocking ? "Bloqueante" : "Recomendação";

    public static string Source(QualityFindingSource source) =>
        source == QualityFindingSource.Rule ? "regra" : "agente";

    public static string Hash(string hash) => hash.Length > 12 ? hash[..12] : hash;

    public static string Audit(SpecAuditKind kind) => kind switch
    {
        SpecAuditKind.Created => "Criada",
        SpecAuditKind.DraftRecorded => "Rascunho",
        SpecAuditKind.QuestionAsked => "Pergunta",
        SpecAuditKind.QuestionAnswered => "Resposta",
        SpecAuditKind.AnswersSubmitted => "Respostas enviadas",
        SpecAuditKind.ClarificationRecorded => "Clarify",
        SpecAuditKind.QualityPassed => "Quality aprovou",
        SpecAuditKind.QualityFailed => "Quality barrou",
        SpecAuditKind.QualityLimitReached => "Limite do quality",
        SpecAuditKind.DocumentEdited => "Edição",
        SpecAuditKind.ClarificationRequested => "Nova revisão pedida",
        SpecAuditKind.CriticalityChanged => "Criticidade",
        SpecAuditKind.Approved => "Assinatura",
        SpecAuditKind.Rejected => "Rejeição",
        SpecAuditKind.ApprovalsInvalidated => "Assinaturas invalidadas",
        SpecAuditKind.SpecApproved => "Spec aprovada",
        SpecAuditKind.DevelopmentStarted => "Desenvolvimento iniciado",
        SpecAuditKind.ExecutionAttached => "Execução",
        SpecAuditKind.DevelopmentRetried => "Nova execução",
        SpecAuditKind.AgentFailed => "Falha do agente",
        SpecAuditKind.Retried => "Nova tentativa",
        SpecAuditKind.Discarded => "Descartada",
        _ => kind.ToString(),
    };

    /// <summary>O que falta acontecer, em uma frase, para a lista e para o topo do detalhe.</summary>
    public static string NextStep(SpecificationStatus status, IReadOnlyCollection<PlatformRole> missing) => status switch
    {
        SpecificationStatus.Drafting => "O agente está escrevendo o rascunho a partir do card e do repositório.",
        SpecificationStatus.AwaitingAnswers => "PO ou Tech Lead: responda às perguntas e envie as respostas.",
        SpecificationStatus.Clarifying => "O agente de clarify está incorporando as respostas e os apontamentos.",
        SpecificationStatus.QualityReview => "O quality está revisando a spec: regras automáticas e depois o agente.",
        SpecificationStatus.NeedsAttention =>
            "O quality barrou a spec no limite de rodadas. Edite a spec, faça uma pergunta ou peça uma nova revisão ao agente.",
        SpecificationStatus.AwaitingApproval => missing.Count == 0
            ? "Todas as assinaturas foram dadas."
            : $"Faltam as assinaturas de: {string.Join(", ", missing.Select(Labels.Role))}.",
        SpecificationStatus.Approved => "Aprovada. Um Tech Lead que assinou pode iniciar o desenvolvimento.",
        SpecificationStatus.InDevelopment => "A squad está desenvolvendo a partir da revisão aprovada.",
        SpecificationStatus.Failed => "Um agente falhou. PO ou Tech Lead pode tentar a etapa de novo.",
        _ => "Descartada. Nada mais acontece com esta spec.",
    };
}
