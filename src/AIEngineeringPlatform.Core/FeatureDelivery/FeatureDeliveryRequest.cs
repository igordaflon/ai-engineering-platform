using System.Text;
using AIEngineeringPlatform.Core.Integrations;
using AIEngineeringPlatform.Core.Specifications;

namespace AIEngineeringPlatform.Core.FeatureDelivery;

/// <summary>O que é preciso para iniciar o workflow.</summary>
/// <param name="Request">A demanda, em texto livre.</param>
/// <param name="RepositoryPath">Pasta local ou URL do repositório alvo. Sem ela, os agentes não conhecem o projeto.</param>
/// <param name="WorkItem">Card de origem da demanda. Com ele, o card é movido para validação depois do PR.</param>
/// <param name="OpenPullRequest">Abre um pull request com o commit da squad. Exige repositório.</param>
/// <param name="Spec">Spec aprovada de onde a execução parte. Sem ela, a demanda passa pelo Requirements Agent.</param>
public sealed record FeatureDeliveryRequest(
    string Request,
    string? RepositoryPath = null,
    WorkItem? WorkItem = null,
    bool OpenPullRequest = false,
    ApprovedSpecification? Spec = null)
{
    /// <summary>
    /// Desenvolvimento a partir da revisão aprovada: o workflow recebe a spec, e não o card. O PR é aberto e o
    /// card vai para validação no fim.
    /// </summary>
    public static FeatureDeliveryRequest FromApprovedSpecification(Specification specification, SpecRevision revision)
    {
        if (specification.Status != SpecificationStatus.InDevelopment
            || !string.Equals(specification.ApprovedHash, revision.ContentHash, StringComparison.Ordinal)
            || !revision.HasIntegrity())
        {
            throw new SpecificationRuleException("Só uma revisão aprovada e íntegra, com o desenvolvimento iniciado, pode ir para o workflow.");
        }

        var document = revision.Document;
        var text = new StringBuilder($"{specification.WorkItemKey}: {document.Title}").AppendLine().AppendLine().Append(document.Summary);
        var card = new WorkItem(
            specification.WorkItemKey,
            specification.SourceTitle,
            specification.SourceDescription,
            specification.SourceAcceptanceCriteria,
            Status: string.Empty,
            specification.WorkItemUrl);

        var signatures = specification.ValidApprovals
            .OrderBy(approval => approval.Role)
            .Select(approval => new ApprovedSignature(approval.Role, approval.UserName, approval.CreatedAt))
            .ToList();

        return new FeatureDeliveryRequest(
            text.ToString(),
            specification.Repository,
            card,
            OpenPullRequest: true,
            new ApprovedSpecification(
                specification.Id,
                revision.Number,
                revision.ContentHash,
                specification.Criticality ?? Criticality.High,
                document,
                signatures,
                SpecMarkdown.Render(specification, revision)));
    }
}

/// <summary>A revisão aprovada que o workflow recebe, com o que é preciso para gravá-la na branch e citá-la no PR.</summary>
/// <param name="Markdown">O documento em Markdown, gravado em <see cref="FilePath"/> na branch.</param>
public sealed record ApprovedSpecification(
    Guid SpecificationId,
    int RevisionNumber,
    string ContentHash,
    Criticality Criticality,
    SpecDocument Document,
    IReadOnlyList<ApprovedSignature> Signatures,
    string Markdown)
{
    /// <summary>Onde a spec aprovada fica no repositório: specs/KAN-12.md.</summary>
    public string FilePath(string workItemKey) => $"specs/{workItemKey}.md";

    /// <summary>Os critérios CA-xx como texto, para o campo acceptanceCriteria dos agentes.</summary>
    public IReadOnlyList<string> AcceptanceCriteria =>
        Document.AcceptanceCriteria
            .Select(criterion => $"{criterion.Id}: {criterion.Description} (verifica {string.Join(", ", criterion.RequirementIds)})")
            .ToList();

    /// <summary>
    /// Os requisitos da spec no formato do Requirements Agent. Sem ambiguidades: elas foram resolvidas no
    /// clarify, e as respostas viraram parte do documento.
    /// </summary>
    public RequirementsResult ToRequirements() => new(
        Document.Summary,
        Document.BusinessProblem,
        Document.FunctionalRequirements,
        Document.NonFunctionalRequirements,
        Document.BusinessRules,
        [.. Document.Constraints, .. Document.OutOfScope.Select(item => $"Fora do escopo: {item}")],
        Document.Assumptions,
        [],
        Document.Risks);
}

public sealed record ApprovedSignature(PlatformRole Role, string UserName, DateTimeOffset SignedAt);
