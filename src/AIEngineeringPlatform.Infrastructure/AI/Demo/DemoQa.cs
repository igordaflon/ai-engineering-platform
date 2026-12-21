using AIEngineeringPlatform.Core.FeatureDelivery;

namespace AIEngineeringPlatform.Infrastructure.AI.Demo;

internal static class DemoQa
{
    public static QaResult Create(FeatureDeliveryContext context)
    {
        var requirements = DemoText.Require(context.Requirements, AgentIds.Requirements);
        var architecture = DemoText.Require(context.Architecture, AgentIds.Architecture);
        var implementation = DemoText.Require(context.Implementation, AgentIds.Developer);

        var scenarios = new List<TestScenario>();

        void Add(ScenarioType type, string title, string given, string when, string then, string requirementId) =>
            scenarios.Add(new($"CT-{scenarios.Count + 1:00}", type, title, given, when, then, [requirementId]));

        foreach (var requirement in requirements.FunctionalRequirements)
        {
            Add(ScenarioType.Positive, $"Atender {requirement.Id}",
                "uma solicitação válida de um usuário autorizado",
                $"a solução executar {requirement.Id}",
                $"o resultado cumpre: {requirement.Description}",
                requirement.Id);
        }

        foreach (var rule in requirements.BusinessRules)
        {
            Add(ScenarioType.Negative, $"Impedir violação de {rule.Id}",
                $"uma situação que contraria {rule.Id}",
                "a solicitação for processada",
                $"a solução preserva a regra: {rule.Description}",
                rule.Id);
        }

        // O último requisito funcional trata das respostas a solicitações inválidas.
        var errorHandlingId = requirements.FunctionalRequirements[^1].Id;
        Add(ScenarioType.EdgeCase, "Entrada vazia ou malformada",
            "um identificador vazio, muito longo ou com caracteres especiais",
            $"{architecture.Components[0].Name} receber a solicitação",
            "a resposta é um erro de validação, sem acesso à fonte de dados",
            errorHandlingId);
        Add(ScenarioType.EdgeCase, "Fonte de dados indisponível",
            "a fonte de dados fora do ar",
            "uma solicitação válida for recebida",
            "a resposta é um erro controlado e o evento é registrado em log",
            errorHandlingId);

        var scenariosByRequirement = scenarios.ToLookup(scenario => scenario.RequirementIds[0], scenario => scenario.Id);
        var coverage = requirements.FunctionalRequirements
            .Concat(requirements.BusinessRules)
            .Concat(requirements.NonFunctionalRequirements)
            .Select(requirement => scenariosByRequirement.Contains(requirement.Id)
                ? new RequirementCoverage(requirement.Id, true, string.Join(", ", scenariosByRequirement[requirement.Id]))
                : new RequirementCoverage(requirement.Id, false, "Exige validação não funcional específica, ainda não definida."))
            .ToList();

        return new QaResult(
            $"{DemoText.SimulatedPrefix} {scenarios.Count} cenários propostos para os {implementation.Steps.Count} passos da implementação; "
            + $"{coverage.Count(item => item.IsCovered)} de {coverage.Count} requisitos e regras cobertos. Nenhum teste foi executado.",
            scenarios,
            coverage,
            [.. implementation.Impacts.Select(impact => $"Verificar o efeito de: {impact}")]);
    }
}
