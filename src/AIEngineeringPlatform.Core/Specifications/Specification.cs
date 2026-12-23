using System.Text.Json;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Integrations;

namespace AIEngineeringPlatform.Core.Specifications;

/// <summary>
/// A spec de um card, do rascunho do agente até o início do desenvolvimento. Todas as regras do fluxo ficam
/// aqui, e não nos serviços ou nas telas: assinatura vale só para o hash atual, uma pessoa assina por um papel,
/// editar invalida as assinaturas, rebaixar a criticidade exige o papel dispensado, e só um Tech Lead que
/// assinou inicia o desenvolvimento.
/// </summary>
public sealed class Specification
{
    private static readonly SpecificationStatus[] AgentStatuses =
        [SpecificationStatus.Drafting, SpecificationStatus.Clarifying, SpecificationStatus.QualityReview];

    private static readonly SpecificationStatus[] EditableStatuses =
    [
        SpecificationStatus.AwaitingAnswers, SpecificationStatus.NeedsAttention,
        SpecificationStatus.AwaitingApproval, SpecificationStatus.Approved,
    ];

    private readonly List<SpecRevision> _revisions = [];
    private readonly List<ClarificationQuestion> _questions = [];
    private readonly List<QualityReport> _qualityReports = [];
    private readonly List<SpecApproval> _approvals = [];
    private readonly List<SpecAuditEvent> _auditEvents = [];

    private Specification()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Card de origem, como KAN-12.</summary>
    public string WorkItemKey { get; private set; } = string.Empty;

    public string WorkItemUrl { get; private set; } = string.Empty;

    /// <summary>Título do card quando a spec foi criada. O card pode mudar depois; a spec não acompanha.</summary>
    public string SourceTitle { get; private set; } = string.Empty;

    public string SourceDescription { get; private set; } = string.Empty;

    /// <summary>Critérios de aceite do card, em JSON.</summary>
    public string SourceAcceptanceCriteriaJson { get; private set; } = "[]";

    /// <summary>Hash do título, descrição e critérios do card, para avisar quando o card mudou depois da criação.</summary>
    public string SourceHash { get; private set; } = string.Empty;

    /// <summary>Pasta local ou URL do repositório alvo.</summary>
    public string Repository { get; private set; } = string.Empty;

    public SpecificationStatus Status { get; private set; }

    /// <summary>Etapa que falhou, para onde a spec volta ao tentar de novo.</summary>
    public SpecificationStatus? FailedStatus { get; private set; }

    public string? FailureMessage { get; private set; }

    /// <summary>Última criticidade sugerida pelo agente.</summary>
    public Criticality? SuggestedCriticality { get; private set; }

    /// <summary>Criticidade vigente. Nula antes do primeiro rascunho.</summary>
    public Criticality? Criticality { get; private set; }

    public string? CriticalityJustification { get; private set; }

    /// <summary>Reprovações do quality desde a última intervenção de uma pessoa.</summary>
    public int QualityRounds { get; private set; }

    /// <summary>Token de concorrência: duas pessoas não alteram a spec ao mesmo tempo.</summary>
    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Hash da revisão aprovada. Nulo enquanto faltam assinaturas.</summary>
    public string? ApprovedHash { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    public string? StartedById { get; private set; }

    public string? StartedByName { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    /// <summary>Execução do workflow de desenvolvimento criada a partir da spec.</summary>
    public Guid? ExecutionId { get; private set; }

    public IReadOnlyList<SpecRevision> Revisions => _revisions;

    public IReadOnlyList<ClarificationQuestion> Questions => _questions;

    public IReadOnlyList<QualityReport> QualityReports => _qualityReports;

    public IReadOnlyList<SpecApproval> Approvals => _approvals;

    public IReadOnlyList<SpecAuditEvent> AuditEvents => _auditEvents;

    public IReadOnlyList<string> SourceAcceptanceCriteria =>
        JsonSerializer.Deserialize<List<string>>(SourceAcceptanceCriteriaJson, FeatureDeliveryJson.Options) ?? [];

    public SpecRevision? CurrentRevision => _revisions.MaxBy(revision => revision.Number);

    public IEnumerable<ClarificationQuestion> OpenQuestions => _questions.Where(question => question.IsOpen);

    /// <summary>Assinaturas de aprovação que valem para a revisão atual.</summary>
    public IReadOnlyList<SpecApproval> ValidApprovals =>
        CurrentRevision is { } current ? _approvals.Where(approval => approval.IsValidFor(current)).ToList() : [];

    public bool IsAwaitingAgent => AgentStatuses.Contains(Status);

    public static Specification Create(WorkItem card, string repository)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        var now = DateTimeOffset.UtcNow;
        var specification = new Specification
        {
            Id = Guid.CreateVersion7(),
            WorkItemKey = card.Key,
            WorkItemUrl = card.Url,
            SourceTitle = card.Title,
            SourceDescription = card.Description,
            SourceAcceptanceCriteriaJson = JsonSerializer.Serialize(card.AcceptanceCriteria, FeatureDeliveryJson.Options),
            SourceHash = ComputeSourceHash(card),
            Repository = repository.Trim(),
            Status = SpecificationStatus.Drafting,
            CreatedAt = now,
            UpdatedAt = now,
        };
        specification.Audit(SpecAuditKind.Created, SpecActor.System, $"Spec criada a partir de {card.Key}: {card.Title}");
        return specification;
    }

    /// <summary>Hash do conteúdo do card que importa para a spec.</summary>
    public static string ComputeSourceHash(WorkItem card) =>
        SpecRevision.ComputeHash(JsonSerializer.Serialize(
            new { card.Title, card.Description, card.AcceptanceCriteria }, FeatureDeliveryJson.Options));

    /// <summary>O card mudou desde que a spec foi criada. A spec não muda sozinha: o painel só avisa.</summary>
    public bool SourceChanged(WorkItem card) => !string.Equals(ComputeSourceHash(card), SourceHash, StringComparison.Ordinal);

    // ---- Etapas dos agentes -------------------------------------------------------------------------------

    /// <summary>Primeira versão, gerada pelo agente a partir do card e do repositório.</summary>
    public void RecordDraft(SpecDraft draft)
    {
        EnsureStatus(SpecificationStatus.Drafting);
        AddRevision(draft.Document, SpecActor.System, "Rascunho gerado a partir do card");
        ApplySuggestedCriticality(draft);
        Audit(SpecAuditKind.DraftRecorded, SpecActor.System,
            $"Revisão 1 gerada. Criticidade sugerida: {draft.SuggestedCriticality}.");
        AskAgentQuestions(draft.Questions);
    }

    /// <summary>Nova revisão do agente, com as respostas, achados do quality ou rejeições incorporados.</summary>
    public void RecordClarification(SpecDraft draft)
    {
        EnsureStatus(SpecificationStatus.Clarifying);
        var revision = AddRevision(draft.Document, SpecActor.System, "Revisão do agente de clarify");
        ApplySuggestedCriticality(draft);
        Audit(SpecAuditKind.ClarificationRecorded, SpecActor.System,
            $"Revisão {revision.Number} gerada. Criticidade sugerida: {draft.SuggestedCriticality}; vigente: {Criticality}.");
        AskAgentQuestions(draft.Questions);
    }

    /// <summary>Resultado do quality para a revisão atual: verificações fixas e avaliação do agente.</summary>
    public QualityReport RecordQuality(IReadOnlyList<QualityFinding> findings, ApprovalPolicy policy)
    {
        EnsureStatus(SpecificationStatus.QualityReview);
        var report = QualityReport.Create(Id, CurrentRevisionOrThrow.Number, QualityRounds + 1, findings);
        _qualityReports.Add(report);

        if (report.Passed)
        {
            QualityRounds = 0;
            Status = SpecificationStatus.AwaitingApproval;
            Audit(SpecAuditKind.QualityPassed, SpecActor.System, $"Quality aprovou a revisão {report.RevisionNumber}.");
            return report;
        }

        QualityRounds++;
        var blocking = findings.Count(finding => finding.Severity == QualityFindingSeverity.Blocking);
        if (QualityRounds >= policy.MaxQualityRounds)
        {
            Status = SpecificationStatus.NeedsAttention;
            Audit(SpecAuditKind.QualityLimitReached, SpecActor.System,
                $"Quality reprovou {QualityRounds} vezes ({blocking} achados bloqueantes na última). A spec precisa de uma pessoa.");
        }
        else
        {
            Status = SpecificationStatus.Clarifying;
            Audit(SpecAuditKind.QualityFailed, SpecActor.System,
                $"Quality reprovou a revisão {report.RevisionNumber} com {blocking} achados bloqueantes (rodada {QualityRounds} de {policy.MaxQualityRounds}).");
        }

        return report;
    }

    /// <summary>O que o agente de clarify precisa tratar além das respostas: achados e rejeições da revisão atual.</summary>
    public SpecFeedback PendingFeedback()
    {
        var current = CurrentRevisionOrThrow;
        var failedReport = _qualityReports
            .Where(report => report.RevisionNumber == current.Number && !report.Passed)
            .MaxBy(report => report.CreatedAt);
        var rejections = _approvals
            .Where(approval => approval.Decision == ApprovalDecision.Rejected && approval.RevisionNumber == current.Number)
            .Select(approval => new SpecRejection(approval.Role, approval.UserName, approval.Comment))
            .ToList();
        return new SpecFeedback(failedReport?.Findings ?? [], rejections);
    }

    /// <summary>Um agente falhou. A spec fica parada até alguém tentar de novo.</summary>
    public void Fail(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (!IsAwaitingAgent)
        {
            throw new SpecificationRuleException($"A spec não está numa etapa de agente (estado atual: {Status}).");
        }

        FailedStatus = Status;
        FailureMessage = message;
        Status = SpecificationStatus.Failed;
        Audit(SpecAuditKind.AgentFailed, SpecActor.System, $"Falha na etapa {FailedStatus}: {message}");
    }

    // ---- Ações de pessoas ---------------------------------------------------------------------------------

    public void AnswerQuestion(Guid questionId, string answer, SpecActor actor)
    {
        RequireAnyRole(actor, "responder às perguntas", PlatformRole.ProductOwner, PlatformRole.TechLead);
        EnsureStatus(SpecificationStatus.AwaitingAnswers);
        RequireText(answer, "A resposta");
        var question = _questions.FirstOrDefault(item => item.Id == questionId)
            ?? throw new SpecificationRuleException("A pergunta não pertence a esta spec.");
        if (question.RevisionNumber != CurrentRevisionOrThrow.Number)
        {
            throw new SpecificationRuleException("A pergunta é de uma revisão anterior e já foi tratada.");
        }

        var replaced = question.Answer is not null;
        question.RecordAnswer(answer, actor);
        Audit(SpecAuditKind.QuestionAnswered, actor,
            $"{(replaced ? "Resposta alterada" : "Resposta registrada")}: \"{Shorten(question.Text)}\"");
    }

    /// <summary>Envia as respostas ao agente de clarify. Exige todas as perguntas respondidas.</summary>
    public void SubmitAnswers(SpecActor actor)
    {
        RequireAnyRole(actor, "enviar as respostas", PlatformRole.ProductOwner, PlatformRole.TechLead);
        EnsureStatus(SpecificationStatus.AwaitingAnswers);
        if (OpenQuestions.Count() is var open and > 0)
        {
            throw new SpecificationRuleException($"Ainda há {open} pergunta(s) sem resposta.");
        }

        Status = SpecificationStatus.Clarifying;
        Audit(SpecAuditKind.AnswersSubmitted, actor, "Respostas enviadas ao agente de clarify.");
    }

    /// <summary>
    /// Edição direta do conteúdo. Invalida todas as assinaturas e devolve a spec ao quality, que volta a ter
    /// todas as rodadas.
    /// </summary>
    public SpecRevision EditDocument(SpecDocument document, string reason, SpecActor actor)
    {
        RequireAnyRole(actor, "editar a spec", PlatformRole.ProductOwner, PlatformRole.TechLead);
        EnsureStatus(EditableStatuses);
        RequireText(reason, "O motivo da edição");
        if (OpenQuestions.Any())
        {
            throw new SpecificationRuleException("Responda às perguntas abertas antes de editar a spec.");
        }

        var revision = AddRevision(document, actor, reason.Trim());
        InvalidateApprovals($"Conteúdo editado por {actor.Name} (revisão {revision.Number}).", actor);
        QualityRounds = 0;
        Status = SpecificationStatus.QualityReview;
        Audit(SpecAuditKind.DocumentEdited, actor, $"Revisão {revision.Number} criada: {reason.Trim()}");
        return revision;
    }

    /// <summary>Depois do limite do quality, pede ao agente uma nova tentativa, com as rodadas zeradas.</summary>
    public void RequestClarification(SpecActor actor)
    {
        RequireAnyRole(actor, "pedir uma nova revisão", PlatformRole.ProductOwner, PlatformRole.TechLead);
        EnsureStatus(SpecificationStatus.NeedsAttention);
        QualityRounds = 0;
        Status = SpecificationStatus.Clarifying;
        Audit(SpecAuditKind.ClarificationRequested, actor, "Nova revisão do agente de clarify solicitada.");
    }

    /// <summary>Acrescenta uma pergunta de uma pessoa. A spec volta a aguardar respostas.</summary>
    public ClarificationQuestion AskQuestion(string text, SpecActor actor)
    {
        RequireAnyRole(actor, "fazer perguntas", PlatformRole.ProductOwner, PlatformRole.TechLead);
        EnsureStatus([SpecificationStatus.AwaitingAnswers, SpecificationStatus.NeedsAttention]);
        RequireText(text, "A pergunta");
        var question = ClarificationQuestion.Create(Id, CurrentRevisionOrThrow.Number, QuestionOrigin.Person, text);
        _questions.Add(question);
        Status = SpecificationStatus.AwaitingAnswers;
        Audit(SpecAuditKind.QuestionAsked, actor, $"Pergunta: \"{Shorten(question.Text)}\"");
        return question;
    }

    /// <summary>
    /// Muda a criticidade. Subir é livre para qualquer papel. Rebaixar exige o papel mais alto que deixaria
    /// de ser exigido. As assinaturas continuam válidas: o conteúdo não mudou.
    /// </summary>
    public void ChangeCriticality(Criticality criticality, string justification, SpecActor actor, ApprovalPolicy policy)
    {
        if (actor.IsSystem || actor.Roles.Count == 0)
        {
            throw new SpecificationRuleException("Só uma pessoa com papel na plataforma pode mudar a criticidade.");
        }

        EnsureStatus(EditableStatuses);
        RequireText(justification, "A justificativa");
        var current = Criticality ?? throw new SpecificationRuleException("A spec ainda não tem criticidade.");
        if (criticality == current)
        {
            return;
        }

        if (criticality < current)
        {
            var dropped = policy.RequiredRoles(current).Except(policy.RequiredRoles(criticality)).ToList();
            if (dropped.Count > 0 && !actor.HasRole(dropped.Max()))
            {
                throw new SpecificationRuleException(
                    $"Rebaixar de {current} para {criticality} dispensa {string.Join(", ", dropped)}: exige o papel {dropped.Max()}.");
            }
        }

        Criticality = criticality;
        CriticalityJustification = justification.Trim();
        Audit(SpecAuditKind.CriticalityChanged, actor, $"Criticidade: {current} → {criticality}. {justification.Trim()}");

        if (Status == SpecificationStatus.Approved && !HasAllApprovals(policy))
        {
            Status = SpecificationStatus.AwaitingApproval;
            ApprovedHash = null;
            ApprovedAt = null;
        }

        TryCompleteApproval(policy);
    }

    /// <summary>Assina, num papel exigido pela criticidade, a revisão atual.</summary>
    public SpecApproval Approve(PlatformRole role, string comment, SpecActor actor, ApprovalPolicy policy)
    {
        EnsureStatus(SpecificationStatus.AwaitingApproval);
        var revision = CurrentRevisionOrThrow;
        RequireSigner(role, actor, policy);
        RequireText(comment, "O comentário da assinatura");

        var valid = ValidApprovals;
        if (valid.Any(approval => approval.Role == role))
        {
            throw new SpecificationRuleException($"O papel {role} já assinou esta revisão.");
        }

        if (valid.Any(approval => approval.UserId == actor.Id))
        {
            throw new SpecificationRuleException("Você já assinou esta revisão em outro papel. Cada papel precisa de uma pessoa diferente.");
        }

        var approval = SpecApproval.Create(Id, revision, role, ApprovalDecision.Approved, actor, comment);
        _approvals.Add(approval);
        Audit(SpecAuditKind.Approved, actor, $"Assinou como {role} a revisão {revision.Number} ({Short(revision.ContentHash)}): {approval.Comment}");
        TryCompleteApproval(policy);
        return approval;
    }

    /// <summary>Rejeita com motivo. Todas as assinaturas caem, e o agente de clarify trata o motivo.</summary>
    public SpecApproval Reject(PlatformRole role, string reason, SpecActor actor, ApprovalPolicy policy)
    {
        EnsureStatus([SpecificationStatus.AwaitingApproval, SpecificationStatus.Approved]);
        var revision = CurrentRevisionOrThrow;
        RequireSigner(role, actor, policy);
        RequireText(reason, "O motivo da rejeição");

        var rejection = SpecApproval.Create(Id, revision, role, ApprovalDecision.Rejected, actor, reason);
        _approvals.Add(rejection);
        Audit(SpecAuditKind.Rejected, actor, $"Rejeitou como {role} a revisão {revision.Number}: {rejection.Comment}");
        InvalidateApprovals($"Rejeitada por {actor.Name} ({role}).", actor);
        Status = SpecificationStatus.Clarifying;
        return rejection;
    }

    /// <summary>
    /// Inicia o desenvolvimento. Só um Tech Lead que assinou a revisão aprovada, e só se o conteúdo gravado
    /// ainda corresponder ao hash aprovado.
    /// </summary>
    /// <returns>A revisão aprovada, que é o que o workflow recebe.</returns>
    public SpecRevision Start(SpecActor actor)
    {
        RequireAnyRole(actor, "iniciar o desenvolvimento", PlatformRole.TechLead);
        EnsureStatus(SpecificationStatus.Approved);
        var revision = CurrentRevisionOrThrow;
        if (!string.Equals(revision.ContentHash, ApprovedHash, StringComparison.Ordinal))
        {
            throw new SpecificationRuleException("A revisão atual não é a que foi aprovada.");
        }

        if (!revision.HasIntegrity())
        {
            throw new SpecificationRuleException(
                $"O conteúdo da revisão {revision.Number} não corresponde ao hash assinado. A spec pode ter sido alterada fora da plataforma.");
        }

        if (!ValidApprovals.Any(approval => approval.Role == PlatformRole.TechLead && approval.UserId == actor.Id))
        {
            throw new SpecificationRuleException("Só o Tech Lead que assinou esta revisão pode iniciar o desenvolvimento.");
        }

        Status = SpecificationStatus.InDevelopment;
        StartedById = actor.Id;
        StartedByName = actor.Name;
        StartedAt = DateTimeOffset.UtcNow;
        Audit(SpecAuditKind.DevelopmentStarted, actor, $"Desenvolvimento iniciado com a revisão {revision.Number} ({Short(revision.ContentHash)}).");
        return revision;
    }

    public void AttachExecution(Guid executionId)
    {
        EnsureStatus(SpecificationStatus.InDevelopment);
        if (ExecutionId is not null)
        {
            throw new SpecificationRuleException("A spec já tem uma execução.");
        }

        ExecutionId = executionId;
        Audit(SpecAuditKind.ExecutionAttached, SpecActor.System, $"Execução {executionId} criada.");
    }

    /// <summary>
    /// Nova tentativa do desenvolvimento com a mesma revisão aprovada, depois de uma execução que falhou. Só o
    /// Tech Lead que assinou, e só se o conteúdo continuar íntegro. As assinaturas continuam valendo.
    /// </summary>
    /// <param name="executionFailed">A execução anterior falhou ou terminou sem PR. Quem chama confere no histórico.</param>
    public void RetryDevelopment(SpecActor actor, bool executionFailed)
    {
        RequireAnyRole(actor, "tentar o desenvolvimento de novo", PlatformRole.TechLead);
        EnsureStatus(SpecificationStatus.InDevelopment);
        if (ExecutionId is not { } previous || !executionFailed)
        {
            throw new SpecificationRuleException("Só uma execução de desenvolvimento que falhou pode ser tentada de novo.");
        }

        if (!CurrentRevisionOrThrow.HasIntegrity()
            || !string.Equals(CurrentRevisionOrThrow.ContentHash, ApprovedHash, StringComparison.Ordinal))
        {
            throw new SpecificationRuleException("O conteúdo da revisão não corresponde ao hash assinado.");
        }

        if (!ValidApprovals.Any(approval => approval.Role == PlatformRole.TechLead && approval.UserId == actor.Id))
        {
            throw new SpecificationRuleException("Só o Tech Lead que assinou esta revisão pode tentar o desenvolvimento de novo.");
        }

        ExecutionId = null;
        StartedById = actor.Id;
        StartedByName = actor.Name;
        StartedAt = DateTimeOffset.UtcNow;
        Audit(SpecAuditKind.DevelopmentRetried, actor, $"Nova execução de desenvolvimento solicitada; a execução {previous} falhou.");
    }

    public void Retry(SpecActor actor)
    {
        RequireAnyRole(actor, "tentar de novo", PlatformRole.ProductOwner, PlatformRole.TechLead);
        EnsureStatus(SpecificationStatus.Failed);
        Status = FailedStatus ?? throw new InvalidOperationException("A spec falhou sem etapa registrada.");
        FailedStatus = null;
        FailureMessage = null;
        Audit(SpecAuditKind.Retried, actor, $"Nova tentativa da etapa {Status}.");
    }

    public void Discard(string reason, SpecActor actor)
    {
        RequireAnyRole(actor, "descartar a spec", PlatformRole.TechLead);
        RequireText(reason, "O motivo do descarte");
        if (Status is SpecificationStatus.InDevelopment or SpecificationStatus.Discarded)
        {
            throw new SpecificationRuleException($"A spec não pode ser descartada no estado {Status}.");
        }

        InvalidateApprovals("Spec descartada.", actor);
        Status = SpecificationStatus.Discarded;
        Audit(SpecAuditKind.Discarded, actor, reason.Trim());
    }

    /// <summary>Papéis que ainda precisam assinar a revisão atual.</summary>
    public IReadOnlyList<PlatformRole> MissingApprovals(ApprovalPolicy policy) =>
        Criticality is { } criticality
            ? policy.RequiredRoles(criticality).Except(ValidApprovals.Select(approval => approval.Role)).ToList()
            : [];

    // ---- Internos -----------------------------------------------------------------------------------------

    private SpecRevision CurrentRevisionOrThrow =>
        CurrentRevision ?? throw new SpecificationRuleException("A spec ainda não tem conteúdo.");

    private SpecRevision AddRevision(SpecDocument document, SpecActor author, string reason)
    {
        ArgumentNullException.ThrowIfNull(document);
        var revision = SpecRevision.Create(Id, (CurrentRevision?.Number ?? 0) + 1, document, author, reason);
        _revisions.Add(revision);
        return revision;
    }

    /// <summary>O agente pode subir a criticidade, mas nunca baixá-la.</summary>
    private void ApplySuggestedCriticality(SpecDraft draft)
    {
        SuggestedCriticality = draft.SuggestedCriticality;
        if (Criticality is null || draft.SuggestedCriticality > Criticality)
        {
            Criticality = draft.SuggestedCriticality;
            CriticalityJustification = draft.CriticalityJustification.Trim();
        }
    }

    private void AskAgentQuestions(IReadOnlyList<string> questions)
    {
        var revision = CurrentRevisionOrThrow.Number;
        foreach (var text in questions.Where(text => !string.IsNullOrWhiteSpace(text)))
        {
            var question = ClarificationQuestion.Create(Id, revision, QuestionOrigin.Agent, text);
            _questions.Add(question);
            Audit(SpecAuditKind.QuestionAsked, SpecActor.System, $"Pergunta: \"{Shorten(question.Text)}\"");
        }

        Status = OpenQuestions.Any() ? SpecificationStatus.AwaitingAnswers : SpecificationStatus.QualityReview;
    }

    private void InvalidateApprovals(string reason, SpecActor actor)
    {
        var valid = _approvals.Where(approval => approval.Decision == ApprovalDecision.Approved && approval.InvalidatedAt is null).ToList();
        foreach (var approval in valid)
        {
            approval.Invalidate(reason);
        }

        if (valid.Count > 0)
        {
            Audit(SpecAuditKind.ApprovalsInvalidated, actor, $"{valid.Count} assinatura(s) invalidada(s). {reason}");
        }

        ApprovedHash = null;
        ApprovedAt = null;
    }

    private bool HasAllApprovals(ApprovalPolicy policy) => Criticality is not null && MissingApprovals(policy).Count == 0;

    private void TryCompleteApproval(ApprovalPolicy policy)
    {
        if (Status != SpecificationStatus.AwaitingApproval || !HasAllApprovals(policy))
        {
            return;
        }

        var revision = CurrentRevisionOrThrow;
        Status = SpecificationStatus.Approved;
        ApprovedHash = revision.ContentHash;
        ApprovedAt = DateTimeOffset.UtcNow;
        Audit(SpecAuditKind.SpecApproved, SpecActor.System,
            $"Revisão {revision.Number} aprovada ({Short(revision.ContentHash)}) por {string.Join(", ", ValidApprovals.Select(approval => $"{approval.UserName} ({approval.Role})"))}.");
    }

    private void RequireSigner(PlatformRole role, SpecActor actor, ApprovalPolicy policy)
    {
        var criticality = Criticality ?? throw new SpecificationRuleException("A spec ainda não tem criticidade.");
        if (!policy.RequiredRoles(criticality).Contains(role))
        {
            throw new SpecificationRuleException($"A criticidade {criticality} não exige assinatura de {role}.");
        }

        if (!actor.HasRole(role))
        {
            throw new SpecificationRuleException($"Você não tem o papel {role}.");
        }
    }

    private static void RequireAnyRole(SpecActor actor, string action, params PlatformRole[] roles)
    {
        if (!roles.Any(actor.HasRole))
        {
            throw new SpecificationRuleException($"Para {action} é preciso ter um dos papéis: {string.Join(", ", roles)}.");
        }
    }

    private static void RequireText(string? value, string what)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new SpecificationRuleException($"{what} é obrigatório.");
        }
    }

    private void EnsureStatus(params SpecificationStatus[] allowed)
    {
        if (!allowed.Contains(Status))
        {
            throw new SpecificationRuleException($"Ação não permitida no estado atual da spec ({Status}).");
        }
    }

    private void Audit(SpecAuditKind kind, SpecActor actor, string details)
    {
        _auditEvents.Add(SpecAuditEvent.Create(Id, _auditEvents.Count + 1, kind, actor, CurrentRevision?.Number, details));
        Version++;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static string Shorten(string text) => text.Length <= 120 ? text : text[..117] + "...";

    private static string Short(string hash) => hash[..12];
}

/// <summary>O que o agente de clarify trata além das respostas.</summary>
public sealed record SpecFeedback(IReadOnlyList<QualityFinding> QualityFindings, IReadOnlyList<SpecRejection> Rejections);

public sealed record SpecRejection(PlatformRole Role, string UserName, string Reason);
