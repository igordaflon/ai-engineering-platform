using AIEngineeringPlatform.Core.FeatureDelivery;

namespace AIEngineeringPlatform.Infrastructure.AI.Demo;

internal static class DemoArchitecture
{
    public static ArchitectureResult Create(FeatureDeliveryContext context)
    {
        var requirements = DemoText.Require(context.Requirements, AgentIds.Requirements);
        var demand = DemandAnalysis.Analyze(context.OriginalRequest);
        var entity = demand.EntityName;

        var functionalIds = DemoText.Ids(requirements.FunctionalRequirements);
        var ruleIds = DemoText.Ids(requirements.BusinessRules);
        var needsGateway = demand.Capabilities.Any(capability => capability is Capability.Integration or Capability.Notification);

        List<ComponentDesign> components =
        [
            new($"{entity}Endpoint", "Receber a solicitação, validar o formato e traduzir o resultado para HTTP.", functionalIds),
            new($"{entity}Service", "Coordenar o caso de uso e aplicar as regras de negócio.", [.. functionalIds, .. ruleIds]),
            new($"{entity}Repository", "Isolar o acesso aos dados persistidos.", functionalIds),
        ];
        if (needsGateway)
        {
            components.Add(new($"{entity}Gateway", "Encapsular a comunicação com o sistema externo.", functionalIds));
        }

        if (demand.IsUserInterface)
        {
            components.Insert(0, new($"{entity}Page", "Apresentar a funcionalidade ao usuário e consumir o endpoint.", functionalIds));
        }

        List<ArchitectureDecision> decisions =
        [
            new("Organização em camadas", "Separar entrada, caso de uso e acesso a dados.",
                $"Mantém isoladas e verificáveis as regras de negócio ({string.Join(", ", ruleIds)})."),
            new("Comunicação síncrona", "Atender a solicitação na própria requisição.",
                "Não há requisito que justifique mensageria neste momento."),
        ];
        if (demand.HandlesSensitiveData)
        {
            decisions.Add(new("Autorização no endpoint", "Exigir usuário autenticado e autorizado.",
                "A demanda envolve dados sensíveis."));
        }

        return new ArchitectureResult(
            $"{DemoText.SimulatedPrefix} Solução em camadas com {components.Count} componentes para atender a "
            + $"{requirements.FunctionalRequirements.Count} requisitos funcionais.",
            "API em ASP.NET Core com o caso de uso isolado da infraestrutura: a opção mais simples que atende aos requisitos.",
            components,
            [
                new($"I{entity}Repository", "Operações de leitura e escrita necessárias ao caso de uso."),
                new($"{entity}Response", "Dados devolvidos ao solicitante, sem expor o modelo interno."),
            ],
            needsGateway
                ? ["Sistema externo citado na demanda, por meio de contrato HTTP a ser definido."]
                : ["Fonte de dados existente, conforme a premissa registrada nos requisitos."],
            decisions,
            ["Novo contrato público a ser versionado e documentado.", "Nova dependência de leitura sobre a fonte de dados."],
            [
                "A disponibilidade da solução depende da fonte de dados.",
                .. requirements.Ambiguities.Take(1).Select(question => $"Decisão pendente que pode afetar o contrato: {question}"),
            ]);
    }
}
