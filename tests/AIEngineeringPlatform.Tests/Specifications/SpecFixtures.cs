using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Integrations;
using AIEngineeringPlatform.Core.Specifications;

namespace AIEngineeringPlatform.Tests.Specifications;

internal static class SpecFixtures
{
    public static readonly SpecActor ProductOwner = SpecActor.Person("po-1", "Paula PO", PlatformRole.ProductOwner);
    public static readonly SpecActor TechLead = SpecActor.Person("tl-1", "Tiago TL", PlatformRole.TechLead);
    public static readonly SpecActor OtherTechLead = SpecActor.Person("tl-2", "Tânia TL", PlatformRole.TechLead);
    public static readonly SpecActor Architect = SpecActor.Person("ar-1", "Ana Arquitetura", PlatformRole.Architecture);
    public static readonly SpecActor SecurityOfficer = SpecActor.Person("se-1", "Sérgio Segurança", PlatformRole.Security);

    /// <summary>Uma pessoa com dois papéis, para testar a separação de funções.</summary>
    public static readonly SpecActor TechLeadArchitect =
        SpecActor.Person("tla-1", "Téo TL e Arquitetura", PlatformRole.TechLead, PlatformRole.Architecture);

    public static readonly ApprovalPolicy Policy = ApprovalPolicy.Default;

    public static WorkItem Card(params string[] criteria) => new(
        "KAN-7",
        "Exportar pedidos em CSV",
        "O financeiro precisa exportar os pedidos do mês.",
        criteria.Length == 0 ? ["Exporta os pedidos do mês selecionado"] : criteria,
        "Gerar spec",
        "https://example.atlassian.net/browse/KAN-7");

    public static SpecDocument Document(string title = "Exportar pedidos em CSV") => new(
        title,
        "Permitir exportar os pedidos de um mês em CSV.",
        "O financeiro monta a conciliação manualmente.",
        ["Exportação dos pedidos de um mês"],
        ["Exportação em Excel"],
        [new RequirementItem("RF-01", "Exportar os pedidos do mês selecionado em CSV.")],
        [new RequirementItem("RNF-01", "Gerar o arquivo em até 10 segundos para 10 mil pedidos.")],
        [new RequirementItem("RN-01", "Só pedidos faturados entram na exportação.")],
        [new SpecAcceptanceCriterion("CA-01", "Dado um mês com pedidos, quando exporto, então recebo um CSV com eles.", ["RF-01", "RN-01"], 1)],
        ["OrdersController", "OrderExportService"],
        [],
        ["O mês é o do calendário, não o fiscal."],
        ["Volume alto pode deixar a exportação lenta."]);

    public static SpecDraft Draft(Criticality criticality = Criticality.Low, params string[] questions) =>
        new(Document(), criticality, "Mudança só de leitura, sem dados sensíveis.", questions);

    public static Specification NewSpec() => Specification.Create(Card(), "https://github.com/acme/orders.git");

    /// <summary>Spec que passou pelo quality e aguarda assinaturas.</summary>
    public static Specification AwaitingApproval(Criticality criticality = Criticality.Low)
    {
        var specification = NewSpec();
        specification.RecordDraft(Draft(criticality));
        specification.RecordQuality([], Policy);
        return specification;
    }

    public static Specification Approved(Criticality criticality = Criticality.Low)
    {
        var specification = AwaitingApproval(criticality);
        specification.Approve(PlatformRole.TechLead, "De acordo.", TechLead, Policy);
        if (criticality >= Criticality.Medium)
        {
            specification.Approve(PlatformRole.Architecture, "Arquitetura ok.", Architect, Policy);
        }

        if (criticality == Criticality.High)
        {
            specification.Approve(PlatformRole.Security, "Segurança ok.", SecurityOfficer, Policy);
        }

        return specification;
    }

    public static QualityFinding Blocking(string message = "Requisito ambíguo.") =>
        new(QualityFindingSource.Agent, QualityFindingSeverity.Blocking, message);
}
