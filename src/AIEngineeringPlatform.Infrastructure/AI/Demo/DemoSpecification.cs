using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Specifications;

namespace AIEngineeringPlatform.Infrastructure.AI.Demo;

/// <summary>
/// Simulação dos agentes da spec. O rascunho sempre traz uma pergunta, para que a simulação passe pelo clarify
/// e pelas respostas no painel; o clarify incorpora as respostas; o quality aprova com uma recomendação.
/// </summary>
internal static class DemoSpecification
{
    public static SpecDraft Write(SpecificationContext context)
    {
        var card = context.WorkItem;
        var demand = DemandAnalysis.Analyze($"{card.Title}. {card.Description}");

        var functional = DemoText.Number("RF", demand.Capabilities.SelectMany(DemoRequirements.FunctionalFor)
            .Append("Retornar mensagens de erro claras quando a solicitação for inválida."));
        var rules = DemoText.Number("RN", demand.Capabilities.Select(DemoRequirements.RuleFor)
            .Concat(demand.HandlesSensitiveData ? ["Somente usuários autorizados podem acessar os dados envolvidos."] : []));
        var nonFunctional = DemoText.Number("RNF", new[] { "Registrar logs estruturados com identificador de correlação." }
            .Concat(demand.HandlesSensitiveData ? ["Não expor dados sensíveis em logs nem em mensagens de erro (LGPD)."] : []));

        // Um critério por critério do card, e um por requisito funcional: as verificações fixas exigem os dois.
        var criteria = card.AcceptanceCriteria
            .Select((criterion, index) => (Text: $"Dado o cenário descrito no card, então: {criterion}", Ids: (IReadOnlyList<string>)[functional[0].Id], Card: (int?)(index + 1)))
            .Concat(functional.Select(requirement =>
                (Text: $"Dado um usuário autorizado, quando ele usar a funcionalidade, então: {requirement.Description}", Ids: (IReadOnlyList<string>)[requirement.Id], Card: (int?)null)))
            .Select((item, index) => new SpecAcceptanceCriterion($"CA-{index + 1:00}", item.Text, item.Ids, item.Card))
            .ToList();

        var (criticality, justification) = demand switch
        {
            { HandlesSensitiveData: true } => (Criticality.High, "A demanda envolve dados de clientes ou acesso de usuários."),
            _ when demand.Capabilities.Contains(Capability.Integration) || demand.Capabilities.Contains(Capability.Authentication)
                => (Criticality.Medium, "A demanda envolve integração com outro sistema ou autenticação."),
            _ => (Criticality.Low, "Mudança localizada, sem dados sensíveis e fácil de reverter."),
        };

        var document = new SpecDocument(
            card.Title,
            $"{DemoText.SimulatedPrefix} Spec para: {demand.Subject}.",
            $"O card {card.Key} pede \"{demand.Subject}\" de forma confiável e rastreável.",
            [$"{demand.Subject}"],
            ["Mudanças em telas ou fluxos não citados no card."],
            functional,
            nonFunctional,
            rules,
            criteria,
            [$"{demand.EntityName}Service", $"{demand.EntityName}Repository"],
            ["Seguir os padrões de autenticação e publicação já adotados pela organização."],
            ["Os dados necessários já existem em um sistema de origem acessível."],
            ["Regras de negócio não detalhadas no card podem gerar retrabalho."]);

        return new SpecDraft(
            document,
            criticality,
            $"{DemoText.SimulatedPrefix} {justification}",
            [DemoRequirements.AmbiguityFor(demand.Capabilities[0])]);
    }

    public static SpecDraft Clarify(SpecificationContext context)
    {
        var current = context.CurrentDocument
            ?? throw new InvalidOperationException("O contexto do clarify não contém a versão atual da spec.");

        var decisions = (context.Answers ?? [])
            .Select(answer => $"Decisão do time ({answer.AnsweredBy}): {answer.Question} {answer.Answer}");
        var adjustments = (context.Rejections ?? [])
            .Select(rejection => $"Ajuste pedido por {rejection.UserName} ({rejection.Role}): {rejection.Reason}");

        var document = current with
        {
            Assumptions = [.. current.Assumptions.Where(item => !item.StartsWith("Decisão do time", StringComparison.Ordinal)), .. decisions],
            Constraints = [.. current.Constraints, .. adjustments.Where(item => !current.Constraints.Contains(item))],
        };

        return new SpecDraft(
            document,
            context.Criticality ?? Criticality.Low,
            context.CriticalityJustification ?? $"{DemoText.SimulatedPrefix} Criticidade mantida.",
            []);
    }

    public static SpecQualityAssessment Assess(SpecificationContext context) => new(
        $"{DemoText.SimulatedPrefix} A spec de {context.WorkItem.Key} está pronta para ser assinada.",
        [new SpecQualityIssue(QualityFindingSeverity.Advisory, $"{DemoText.SimulatedPrefix} Considere detalhar o volume esperado de uso.")]);
}
