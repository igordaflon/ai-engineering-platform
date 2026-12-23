using AIEngineeringPlatform.Core.Specifications;
using static AIEngineeringPlatform.Tests.Specifications.SpecFixtures;

namespace AIEngineeringPlatform.Tests.Specifications;

public sealed class SpecificationTests
{
    [Fact]
    public void Draft_without_questions_goes_to_quality()
    {
        var specification = NewSpec();

        specification.RecordDraft(Draft());

        Assert.Equal(SpecificationStatus.QualityReview, specification.Status);
        Assert.Equal(1, specification.CurrentRevision!.Number);
        Assert.Equal(Criticality.Low, specification.Criticality);
    }

    [Fact]
    public void Draft_with_questions_waits_for_answers_from_po_or_tech_lead()
    {
        var specification = NewSpec();
        specification.RecordDraft(Draft(Criticality.Low, "Qual o separador do CSV?"));
        var question = Assert.Single(specification.OpenQuestions);

        Assert.Equal(SpecificationStatus.AwaitingAnswers, specification.Status);
        Assert.Throws<SpecificationRuleException>(() => specification.AnswerQuestion(question.Id, "Ponto e vírgula", Architect));
        Assert.Throws<SpecificationRuleException>(() => specification.SubmitAnswers(ProductOwner));

        specification.AnswerQuestion(question.Id, "Ponto e vírgula", ProductOwner);
        specification.SubmitAnswers(ProductOwner);

        Assert.Equal(SpecificationStatus.Clarifying, specification.Status);
        Assert.Equal("Paula PO", question.AnsweredByName);
    }

    [Fact]
    public void Quality_failure_returns_to_clarify_until_the_round_limit()
    {
        var specification = NewSpec();
        specification.RecordDraft(Draft());

        for (var round = 1; round < Policy.MaxQualityRounds; round++)
        {
            specification.RecordQuality([Blocking()], Policy);
            Assert.Equal(SpecificationStatus.Clarifying, specification.Status);
            Assert.Single(specification.PendingFeedback().QualityFindings);
            specification.RecordClarification(Draft());
        }

        specification.RecordQuality([Blocking()], Policy);

        Assert.Equal(SpecificationStatus.NeedsAttention, specification.Status);
        specification.RequestClarification(TechLead);
        Assert.Equal(SpecificationStatus.Clarifying, specification.Status);
        Assert.Equal(0, specification.QualityRounds);
    }

    [Fact]
    public void Advisory_findings_do_not_block_approval()
    {
        var specification = NewSpec();
        specification.RecordDraft(Draft());

        var report = specification.RecordQuality(
            [new QualityFinding(QualityFindingSource.Agent, QualityFindingSeverity.Advisory, "Poderia citar o fuso.")], Policy);

        Assert.True(report.Passed);
        Assert.Equal(SpecificationStatus.AwaitingApproval, specification.Status);
    }

    [Fact]
    public void Low_criticality_is_approved_by_the_tech_lead_and_freezes_the_hash()
    {
        var specification = AwaitingApproval();

        specification.Approve(PlatformRole.TechLead, "De acordo.", TechLead, Policy);

        Assert.Equal(SpecificationStatus.Approved, specification.Status);
        Assert.Equal(specification.CurrentRevision!.ContentHash, specification.ApprovedHash);
        Assert.Equal(64, specification.ApprovedHash!.Length);
    }

    [Fact]
    public void High_criticality_needs_three_different_people()
    {
        var specification = AwaitingApproval(Criticality.High);

        specification.Approve(PlatformRole.TechLead, "Ok.", TechLeadArchitect, Policy);
        var twoRoles = Assert.Throws<SpecificationRuleException>(
            () => specification.Approve(PlatformRole.Architecture, "Ok.", TechLeadArchitect, Policy));
        Assert.Contains("outro papel", twoRoles.Message);

        specification.Approve(PlatformRole.Architecture, "Ok.", Architect, Policy);
        Assert.Equal(SpecificationStatus.AwaitingApproval, specification.Status);
        Assert.Equal([PlatformRole.Security], specification.MissingApprovals(Policy));

        specification.Approve(PlatformRole.Security, "Ok.", SecurityOfficer, Policy);
        Assert.Equal(SpecificationStatus.Approved, specification.Status);
    }

    [Fact]
    public void Signing_requires_the_role_and_a_role_the_criticality_asks_for()
    {
        var specification = AwaitingApproval();

        Assert.Throws<SpecificationRuleException>(() => specification.Approve(PlatformRole.Security, "Ok.", SecurityOfficer, Policy));
        Assert.Throws<SpecificationRuleException>(() => specification.Approve(PlatformRole.TechLead, "Ok.", Architect, Policy));
        Assert.Throws<SpecificationRuleException>(() => specification.Approve(PlatformRole.TechLead, "  ", TechLead, Policy));
    }

    [Fact]
    public void Editing_invalidates_signatures_and_returns_to_quality()
    {
        var specification = Approved(Criticality.Medium);
        var approvedHash = specification.ApprovedHash;

        var revision = specification.EditDocument(Document("Exportar pedidos faturados em CSV"), "Título mais preciso", ProductOwner);

        Assert.Equal(SpecificationStatus.QualityReview, specification.Status);
        Assert.NotEqual(approvedHash, revision.ContentHash);
        Assert.Null(specification.ApprovedHash);
        Assert.Empty(specification.ValidApprovals);
        Assert.All(specification.Approvals, approval => Assert.NotNull(approval.InvalidatedAt));
    }

    [Fact]
    public void Rejection_drops_signatures_and_sends_the_reason_to_clarify()
    {
        var specification = AwaitingApproval(Criticality.Medium);
        specification.Approve(PlatformRole.TechLead, "Ok.", TechLead, Policy);

        specification.Reject(PlatformRole.Architecture, "Falta definir a paginação.", Architect, Policy);

        Assert.Equal(SpecificationStatus.Clarifying, specification.Status);
        Assert.Empty(specification.ValidApprovals);
        var rejection = Assert.Single(specification.PendingFeedback().Rejections);
        Assert.Equal("Falta definir a paginação.", rejection.Reason);

        specification.RecordClarification(Draft(Criticality.Medium));
        Assert.Empty(specification.PendingFeedback().Rejections);
    }

    [Fact]
    public void Lowering_criticality_requires_the_highest_dropped_role()
    {
        var specification = AwaitingApproval(Criticality.High);

        Assert.Throws<SpecificationRuleException>(
            () => specification.ChangeCriticality(Criticality.Medium, "Não há dados sensíveis.", TechLead, Policy));
        Assert.Throws<SpecificationRuleException>(
            () => specification.ChangeCriticality(Criticality.Low, "Mudança trivial.", Architect, Policy));

        specification.ChangeCriticality(Criticality.Medium, "Não há dados sensíveis.", SecurityOfficer, Policy);

        Assert.Equal(Criticality.Medium, specification.Criticality);
    }

    [Fact]
    public void Raising_criticality_after_approval_asks_for_the_new_signatures()
    {
        var specification = Approved();

        specification.ChangeCriticality(Criticality.Medium, "Altera uma API pública.", ProductOwner, Policy);

        Assert.Equal(SpecificationStatus.AwaitingApproval, specification.Status);
        Assert.Null(specification.ApprovedHash);
        Assert.Equal([PlatformRole.Architecture], specification.MissingApprovals(Policy));
    }

    [Fact]
    public void Lowering_criticality_can_complete_the_approval()
    {
        var specification = AwaitingApproval(Criticality.Medium);
        specification.Approve(PlatformRole.TechLead, "Ok.", TechLead, Policy);

        specification.ChangeCriticality(Criticality.Low, "Sem impacto arquitetural.", Architect, Policy);

        Assert.Equal(SpecificationStatus.Approved, specification.Status);
    }

    [Fact]
    public void The_agent_can_raise_but_never_lower_the_criticality()
    {
        var specification = NewSpec();
        specification.RecordDraft(Draft(Criticality.High));
        specification.RecordQuality([Blocking()], Policy);

        specification.RecordClarification(Draft(Criticality.Low));

        Assert.Equal(Criticality.High, specification.Criticality);
        Assert.Equal(Criticality.Low, specification.SuggestedCriticality);
    }

    [Fact]
    public void Only_the_tech_lead_who_signed_can_start()
    {
        var specification = Approved(Criticality.Medium);

        Assert.Throws<SpecificationRuleException>(() => specification.Start(Architect));
        Assert.Throws<SpecificationRuleException>(() => specification.Start(OtherTechLead));

        var revision = specification.Start(TechLead);

        Assert.Equal(SpecificationStatus.InDevelopment, specification.Status);
        Assert.Equal(specification.ApprovedHash, revision.ContentHash);
        Assert.Equal("Tiago TL", specification.StartedByName);
    }

    [Fact]
    public void Starting_fails_when_the_signed_content_was_tampered_with()
    {
        var specification = Approved();
        var revision = specification.CurrentRevision!;
        typeof(SpecRevision).GetProperty(nameof(SpecRevision.Content))!
            .SetValue(revision, revision.Content.Replace("CSV", "XLSX", StringComparison.Ordinal));

        var exception = Assert.Throws<SpecificationRuleException>(() => specification.Start(TechLead));

        Assert.Contains("hash", exception.Message);
        Assert.Equal(SpecificationStatus.Approved, specification.Status);
    }

    [Fact]
    public void Agent_failure_can_be_retried_from_the_same_step()
    {
        var specification = NewSpec();

        specification.Fail("Tempo esgotado.");
        Assert.Equal(SpecificationStatus.Failed, specification.Status);

        specification.Retry(TechLead);
        Assert.Equal(SpecificationStatus.Drafting, specification.Status);
        Assert.Null(specification.FailureMessage);
    }

    [Fact]
    public void Every_change_is_audited_in_order_and_bumps_the_version()
    {
        var specification = Approved();

        var sequences = specification.AuditEvents.Select(audit => audit.Sequence).ToList();

        Assert.Equal(Enumerable.Range(1, sequences.Count), sequences);
        Assert.Equal(sequences.Count, specification.Version);
        Assert.Equal(SpecAuditKind.SpecApproved, specification.AuditEvents[^1].Kind);
    }

    [Fact]
    public void Source_change_is_detected_without_changing_the_spec()
    {
        var specification = NewSpec();

        Assert.False(specification.SourceChanged(Card()));
        Assert.True(specification.SourceChanged(Card("Exporta os pedidos do ano")));
    }

    [Fact]
    public void Actions_are_refused_in_the_wrong_state()
    {
        var specification = NewSpec();

        Assert.Throws<SpecificationRuleException>(() => specification.Approve(PlatformRole.TechLead, "Ok.", TechLead, Policy));
        Assert.Throws<SpecificationRuleException>(() => specification.Start(TechLead));
        Assert.Throws<SpecificationRuleException>(() => specification.EditDocument(Document(), "Edição", TechLead));
    }

    [Fact]
    public void Content_hash_is_stable_for_the_same_document()
    {
        var first = AwaitingApproval().CurrentRevision!;
        var second = AwaitingApproval().CurrentRevision!;

        Assert.Equal(first.ContentHash, second.ContentHash);
        Assert.True(first.HasIntegrity());
    }
}
