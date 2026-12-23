using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Integrations;
using AIEngineeringPlatform.Core.Specifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIEngineeringPlatform.Agents.Specs;

/// <summary>
/// Reflete o estado da spec no card: move de coluna e comenta quando alguém precisa agir. O quadro só mostra o
/// estado; nenhuma coluna dispara o desenvolvimento. Falhas no Jira ficam no log e não desfazem nada na spec.
/// </summary>
public sealed class SpecWorkItemNotifier(
    IWorkItemTracker tracker,
    IOptions<AutomationOptions> options,
    ApprovalPolicy policy,
    ILogger<SpecWorkItemNotifier> logger)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    /// <summary>Atualiza o card depois de uma mudança de estado da spec.</summary>
    public async Task NotifyAsync(Specification specification, SpecificationStatus before)
    {
        if (specification.Status == before)
        {
            return;
        }

        var settings = options.Value;
        if (Column(specification.Status, settings) is { } target && target.Status != Column(before, settings)?.Status)
        {
            await MoveAsync(specification.WorkItemKey, target.Status, target.Setting);
        }

        if (Comment(specification, before) is { } text)
        {
            await CommentAsync(specification, text);
        }
    }

    /// <summary>A spec acabou de ser criada a partir do card.</summary>
    public async Task NotifyCreatedAsync(Specification specification)
    {
        var settings = options.Value;
        await MoveAsync(specification.WorkItemKey, settings.SpecInProgressStatus, "Automation:SpecInProgressStatus");
        await CommentAsync(specification,
            "A AI Squad começou a escrever a spec deste card. Nenhum código será escrito antes de a spec ser "
            + "esclarecida, revisada e assinada no painel.");
    }

    /// <summary>
    /// O card voltou para "Gerar spec", mas já existe uma spec em andamento: o card só volta para a coluna dela.
    /// Sem comentário, para não repetir a cada consulta se a transição falhar.
    /// </summary>
    public async Task RealignAsync(Specification specification)
    {
        if (Column(specification.Status, options.Value) is { } target)
        {
            await MoveAsync(specification.WorkItemKey, target.Status, target.Setting);
        }
    }

    private static (string Status, string Setting)? Column(SpecificationStatus status, AutomationOptions settings) => status switch
    {
        SpecificationStatus.Drafting or SpecificationStatus.AwaitingAnswers or SpecificationStatus.Clarifying
            or SpecificationStatus.QualityReview or SpecificationStatus.NeedsAttention or SpecificationStatus.Failed
            => (settings.SpecInProgressStatus, "Automation:SpecInProgressStatus"),
        SpecificationStatus.AwaitingApproval => (settings.AwaitingApprovalStatus, "Automation:AwaitingApprovalStatus"),
        SpecificationStatus.Approved => (settings.ApprovedStatus, "Automation:ApprovedStatus"),
        SpecificationStatus.InDevelopment => (settings.InProgressStatus, "Automation:InProgressStatus"),
        _ => null,
    };

    private string? Comment(Specification specification, SpecificationStatus before) => specification.Status switch
    {
        SpecificationStatus.AwaitingAnswers =>
            $"A spec tem {specification.OpenQuestions.Count()} pergunta(s) que só o time pode responder. PO ou Tech Lead: responda no painel.",
        SpecificationStatus.NeedsAttention =>
            $"O quality reprovou a spec {specification.QualityRounds} vezes seguidas. Ela precisa de uma pessoa: edite a spec ou peça uma nova revisão no painel.",
        SpecificationStatus.Failed =>
            $"A AI Squad falhou ao trabalhar na spec: {specification.FailureMessage} Um Tech Lead ou a PO pode tentar de novo no painel.",
        SpecificationStatus.AwaitingApproval when before == SpecificationStatus.QualityReview =>
            $"A spec passou no quality e aguarda as assinaturas. Criticidade {Label(specification.Criticality)}: assinam {Roles(specification)}.",
        SpecificationStatus.Clarifying when before is SpecificationStatus.AwaitingApproval or SpecificationStatus.Approved =>
            "A spec foi rejeitada na assinatura e voltou para o clarify. As assinaturas anteriores foram invalidadas.",
        SpecificationStatus.QualityReview when before is SpecificationStatus.AwaitingApproval or SpecificationStatus.Approved =>
            "A spec foi editada e voltou para o quality. As assinaturas anteriores foram invalidadas.",
        SpecificationStatus.Approved =>
            "A spec foi aprovada por todas as assinaturas exigidas. Um Tech Lead que assinou pode iniciar o desenvolvimento no painel.",
        SpecificationStatus.Discarded => "A spec foi descartada no painel.",
        SpecificationStatus.InDevelopment =>
            $"{specification.StartedByName} iniciou o desenvolvimento com a revisão {specification.CurrentRevision?.Number} aprovada. "
            + "A squad recebe a spec assinada, e não o card.",
        _ => null,
    };

    private string Roles(Specification specification) =>
        specification.Criticality is { } criticality
            ? string.Join(", ", policy.RequiredRoles(criticality).Select(Label))
            : "-";

    internal static string Label(Criticality? criticality) => criticality switch
    {
        Criticality.Low => "baixa",
        Criticality.Medium => "média",
        Criticality.High => "alta",
        _ => "não definida",
    };

    internal static string Label(PlatformRole role) => role switch
    {
        PlatformRole.ProductOwner => "PO",
        PlatformRole.TechLead => "Tech Lead",
        PlatformRole.Architecture => "Arquitetura",
        PlatformRole.Security => "Segurança",
        _ => role.ToString(),
    };

    private async Task MoveAsync(string key, string status, string setting)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        try
        {
            await tracker.MoveToAsync(key, status, setting, timeout.Token);
        }
        catch (Exception exception) when (exception is IntegrationException or OperationCanceledException)
        {
            logger.LogWarning("Não foi possível mover {Key} para \"{Status}\": {Error}", key, status, exception.Message);
        }
    }

    private async Task CommentAsync(Specification specification, string text)
    {
        var link = SpecLink(specification.Id);
        using var timeout = new CancellationTokenSource(Timeout);
        try
        {
            await tracker.AddCommentAsync(
                specification.WorkItemKey,
                new WorkItemComment(link is null ? text : text + " Abrir a", link is null ? null : "spec no painel", link),
                timeout.Token);
        }
        catch (Exception exception) when (exception is IntegrationException or OperationCanceledException)
        {
            logger.LogWarning("Não foi possível comentar no card {Key}: {Error}", specification.WorkItemKey, exception.Message);
        }
    }

    private string? SpecLink(Guid id) =>
        options.Value.DashboardUrl is { Length: > 0 } url ? $"{url.TrimEnd('/')}/specs/{id}" : null;
}
