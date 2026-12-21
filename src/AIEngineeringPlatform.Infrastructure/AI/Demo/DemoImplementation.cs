using System.Text;
using AIEngineeringPlatform.Core.FeatureDelivery;
using AIEngineeringPlatform.Core.Workspaces;
using Microsoft.Extensions.AI;

namespace AIEngineeringPlatform.Infrastructure.AI.Demo;

internal static class DemoImplementation
{
    public const string WriteTool = "write_file";

    /// <summary>
    /// Pedido de escrita de um documento com a proposta. O Demo não gera código: o arquivo existe para
    /// que a cópia de trabalho tenha uma alteração real, com commit e, adiante, pull request.
    /// </summary>
    public static FunctionCallContent WriteProposal(FeatureDeliveryContext context)
    {
        var requirements = DemoText.Require(context.Requirements, AgentIds.Requirements);
        var architecture = DemoText.Require(context.Architecture, AgentIds.Architecture);

        var content = new StringBuilder()
            .AppendLine($"# Proposta simulada: {requirements.Summary}")
            .AppendLine()
            .AppendLine("> Gerado pelo DemoProvider, sem uso de IA. Serve para demonstrar o fluxo até o pull request.")
            .AppendLine()
            .AppendLine("## Requisitos")
            .AppendLine();
        foreach (var item in requirements.FunctionalRequirements.Concat(requirements.BusinessRules))
        {
            content.AppendLine($"- **{item.Id}**: {item.Description}");
        }

        content.AppendLine().AppendLine("## Componentes").AppendLine();
        foreach (var component in architecture.Components)
        {
            content.AppendLine($"- **{component.Name}**: {component.Responsibility}");
        }

        return new FunctionCallContent(
            callId: "demo-write-proposal",
            name: WriteTool,
            arguments: new Dictionary<string, object?> { ["path"] = ProposalPath(context), ["content"] = content.ToString() });
    }

    public static ChangedFile ProposalFile(FeatureDeliveryContext context) => new(
        ProposalPath(context),
        context.Review is null ? FileChangeKind.Added : FileChangeKind.Modified,
        $"{DemoText.SimulatedPrefix} Documento com a proposta, criado para demonstrar o fluxo até o pull request.");

    private static string ProposalPath(FeatureDeliveryContext context) =>
        $"docs/squad/{DemandAnalysis.Analyze(context.OriginalRequest).EntityName.ToLowerInvariant()}.md";

    public static ImplementationResult Create(FeatureDeliveryContext context)
    {
        var requirements = DemoText.Require(context.Requirements, AgentIds.Requirements);
        var architecture = DemoText.Require(context.Architecture, AgentIds.Architecture);
        var demand = DemandAnalysis.Analyze(context.OriginalRequest);
        var entity = demand.EntityName;

        // Um passo por componente definido na arquitetura, do núcleo para a borda.
        List<ImplementationStep> steps =
        [
            new(1, $"Definir os contratos: {string.Join(", ", architecture.Contracts.Select(contract => contract.Name))}.", []),
        ];
        foreach (var component in architecture.Components.Reverse())
        {
            steps.Add(new(steps.Count + 1, $"Implementar {component.Name}: {LowerFirst(component.Responsibility)}", component.RequirementIds));
        }

        steps.Add(new(
            steps.Count + 1,
            "Configurar logs, tratamento de erros e injeção de dependência.",
            DemoText.Ids(requirements.NonFunctionalRequirements.Where(
                item => item.Description.StartsWith("Registrar logs", StringComparison.Ordinal)))));

        return new ImplementationResult(
            $"{DemoText.SimulatedPrefix} Proposta em {steps.Count} passos, seguindo os {architecture.Components.Count} componentes da arquitetura. "
            + "Nenhum arquivo foi alterado.",
            steps,
            [
                .. architecture.Components.Select(component => new CodeElement(component.Name, "classe", component.Responsibility)),
                .. architecture.Contracts.Select(contract => new CodeElement(
                    contract.Name, IsInterface(contract.Name) ? "interface" : "record", contract.Description)),
            ],
            [
                new CodeSample($"{entity}Service", "csharp", ServiceSample(entity)),
                new CodeSample($"{entity}Endpoint", "csharp", EndpointSample(entity, demand.HandlesSensitiveData)),
            ],
            [.. architecture.Integrations, "ASP.NET Core Minimal APIs."],
            [
                .. architecture.TechnicalImpacts,
                "Os nomes e as rotas são sugestões e devem seguir o padrão do repositório de destino.",
            ]);
    }

    private static bool IsInterface(string name) => name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]);

    private static string LowerFirst(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    private static string ServiceSample(string entity) => $$"""
        public sealed class {{entity}}Service(I{{entity}}Repository repository)
        {
            public async Task<{{entity}}Response?> GetAsync(string id, CancellationToken cancellationToken)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(id);

                var entity = await repository.FindAsync(id, cancellationToken);
                return entity is null ? null : {{entity}}Response.From(entity);
            }
        }
        """;

    private static string EndpointSample(string entity, bool requiresAuthorization) => $$"""
        app.MapGet("/{{entity.ToLowerInvariant()}}/{id}", async (
            string id, {{entity}}Service service, CancellationToken cancellationToken) =>
                await service.GetAsync(id, cancellationToken) is { } response
                    ? Results.Ok(response)
                    : Results.NotFound()){{(requiresAuthorization ? "\n    .RequireAuthorization()" : string.Empty)}};
        """;
}
