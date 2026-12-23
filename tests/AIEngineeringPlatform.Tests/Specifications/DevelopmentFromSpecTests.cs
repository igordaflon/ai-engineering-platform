using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Specifications;
using static AIEngineeringPlatform.Tests.Specifications.SpecFixtures;

namespace AIEngineeringPlatform.Tests.Specifications;

public sealed class DevelopmentFromSpecTests
{
    [Fact]
    public void Request_carries_the_signed_revision_and_not_the_card()
    {
        var specification = Started(Criticality.Medium);

        var request = FeatureDeliveryRequest.FromApprovedSpecification(specification, specification.CurrentRevision!);

        var spec = Assert.IsType<ApprovedSpecification>(request.Spec);
        Assert.Equal(specification.ApprovedHash, spec.ContentHash);
        Assert.Equal([PlatformRole.TechLead, PlatformRole.Architecture], spec.Signatures.Select(signature => signature.Role));
        Assert.True(request.OpenPullRequest);
        Assert.Equal("https://github.com/acme/orders.git", request.RepositoryPath);
        Assert.Equal("KAN-7", request.WorkItem!.Key);
        Assert.Equal("specs/KAN-7.md", spec.FilePath(request.WorkItem.Key));
        Assert.Equal(["CA-01: Dado um mês com pedidos, quando exporto, então recebo um CSV com eles. (verifica RF-01, RN-01)"], spec.AcceptanceCriteria);
    }

    [Fact]
    public void Requirements_come_from_the_spec_without_ambiguities()
    {
        var specification = Started();
        var spec = FeatureDeliveryRequest.FromApprovedSpecification(specification, specification.CurrentRevision!).Spec!;

        var requirements = spec.ToRequirements();

        Assert.Equal(["RF-01"], requirements.FunctionalRequirements.Select(item => item.Id));
        Assert.Empty(requirements.Ambiguities);
        Assert.Contains("Fora do escopo: Exportação em Excel", requirements.Constraints);
    }

    [Fact]
    public void Only_a_started_spec_goes_to_development()
    {
        var approved = Approved();

        Assert.Throws<SpecificationRuleException>(() => FeatureDeliveryRequest.FromApprovedSpecification(approved, approved.CurrentRevision!));
    }

    [Fact]
    public void Markdown_has_the_hash_the_answers_and_the_signatures()
    {
        var specification = NewSpec();
        specification.RecordDraft(Draft(Criticality.Low, "Qual o separador?"));
        specification.AnswerQuestion(specification.OpenQuestions.Single().Id, "Ponto e vírgula.", ProductOwner);
        specification.SubmitAnswers(ProductOwner);
        specification.RecordClarification(Draft());
        specification.RecordQuality([], Policy);
        specification.Approve(PlatformRole.TechLead, "De acordo | sem ressalvas.", TechLead, Policy);

        var markdown = SpecMarkdown.Render(specification, specification.CurrentRevision!);

        Assert.Contains($"`{specification.ApprovedHash}`", markdown, StringComparison.Ordinal);
        Assert.Contains("**CA-01**", markdown, StringComparison.Ordinal);
        Assert.Contains("Ponto e vírgula.", markdown, StringComparison.Ordinal);
        Assert.Contains("| TechLead | Tiago TL |", markdown, StringComparison.Ordinal);
        Assert.Contains("De acordo \\| sem ressalvas.", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Retry_needs_a_failed_execution_and_the_tech_lead_who_signed()
    {
        var specification = Started();
        Assert.Throws<SpecificationRuleException>(() => specification.RetryDevelopment(TechLead, executionFailed: true));

        var execution = Guid.CreateVersion7();
        specification.AttachExecution(execution);

        Assert.Throws<SpecificationRuleException>(() => specification.RetryDevelopment(TechLead, executionFailed: false));
        Assert.Throws<SpecificationRuleException>(() => specification.RetryDevelopment(OtherTechLead, executionFailed: true));

        specification.RetryDevelopment(TechLead, executionFailed: true);

        Assert.Null(specification.ExecutionId);
        Assert.Equal(SpecificationStatus.InDevelopment, specification.Status);
        Assert.Equal(SpecAuditKind.DevelopmentRetried, specification.AuditEvents[^1].Kind);
    }

    private static Specification Started(Criticality criticality = Criticality.Low)
    {
        var specification = Approved(criticality);
        specification.Start(TechLead);
        return specification;
    }
}
