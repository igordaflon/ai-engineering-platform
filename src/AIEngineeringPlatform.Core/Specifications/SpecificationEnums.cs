namespace AIEngineeringPlatform.Core.Specifications;

/// <summary>
/// Estado da spec. Em <see cref="Drafting"/>, <see cref="Clarifying"/> e <see cref="QualityReview"/> a vez é de
/// um agente; nos demais, de uma pessoa.
/// </summary>
public enum SpecificationStatus
{
    /// <summary>Aguardando o agente gerar a primeira versão a partir do card.</summary>
    Drafting,

    /// <summary>Há perguntas sem resposta. PO ou Tech Lead respondem no painel.</summary>
    AwaitingAnswers,

    /// <summary>Aguardando o agente incorporar respostas, achados do quality ou rejeições numa nova revisão.</summary>
    Clarifying,

    /// <summary>Aguardando as verificações de qualidade.</summary>
    QualityReview,

    /// <summary>O quality reprovou mais vezes que o limite. Uma pessoa decide o próximo passo.</summary>
    NeedsAttention,

    /// <summary>Aguardando as assinaturas que a criticidade exige.</summary>
    AwaitingApproval,

    /// <summary>Todas as assinaturas foram dadas para o conteúdo atual. Um Tech Lead que assinou pode iniciar.</summary>
    Approved,

    /// <summary>O workflow de desenvolvimento foi iniciado a partir da revisão aprovada.</summary>
    InDevelopment,

    /// <summary>Um agente falhou. A etapa pode ser tentada de novo.</summary>
    Failed,

    /// <summary>Descartada por um Tech Lead. Estado final.</summary>
    Discarded,
}

/// <summary>Criticidade da spec. Define as assinaturas exigidas (ver <see cref="ApprovalPolicy"/>).</summary>
public enum Criticality
{
    Low,
    Medium,
    High,
}

/// <summary>
/// Papéis da plataforma, vindos das app roles do Entra ID. A ordem importa: um papel declarado depois
/// é mais alto, e é ele que pode dispensar os de baixo ao rebaixar a criticidade.
/// </summary>
public enum PlatformRole
{
    ProductOwner,
    TechLead,
    Architecture,
    Security,
}

public enum ApprovalDecision
{
    Approved,
    Rejected,
}

/// <summary>Quem gerou a pergunta.</summary>
public enum QuestionOrigin
{
    /// <summary>O agente, ao gerar ou revisar a spec.</summary>
    Agent,

    /// <summary>Uma pessoa, pelo painel.</summary>
    Person,
}

public enum QualityFindingSource
{
    /// <summary>Verificação fixa, sem modelo.</summary>
    Rule,

    /// <summary>Avaliação do agente de quality.</summary>
    Agent,
}

public enum QualityFindingSeverity
{
    /// <summary>Impede a aprovação.</summary>
    Blocking,

    /// <summary>Recomendação. Não impede a aprovação.</summary>
    Advisory,
}

public enum SpecAuditKind
{
    Created,
    DraftRecorded,
    QuestionAsked,
    QuestionAnswered,
    AnswersSubmitted,
    ClarificationRecorded,
    QualityPassed,
    QualityFailed,
    QualityLimitReached,
    DocumentEdited,
    ClarificationRequested,
    CriticalityChanged,
    Approved,
    Rejected,
    ApprovalsInvalidated,
    SpecApproved,
    DevelopmentStarted,
    ExecutionAttached,
    DevelopmentRetried,
    AgentFailed,
    Retried,
    Discarded,
}
