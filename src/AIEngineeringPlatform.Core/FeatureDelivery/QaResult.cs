using System.ComponentModel;

namespace AIEngineeringPlatform.Core.FeatureDelivery;

[Description("Análise de qualidade e testes automatizados da solução.")]
public sealed record QaResult(
    string Summary,
    IReadOnlyList<TestScenario> Scenarios,
    [property: Description("Cobertura de cada requisito e regra de negócio.")] IReadOnlyList<RequirementCoverage> Coverage,
    IReadOnlyList<string> RegressionRisks,
    [property: Description("Arquivos de teste criados ou alterados. Vazio quando não há repositório.")]
    IReadOnlyList<string>? TestFiles = null,
    [property: Description("O que foi executado e o resultado, conforme a saída do comando. Vazio se nada foi executado.")]
    string? TestExecution = null);

public enum ScenarioType
{
    Positive,
    Negative,
    EdgeCase,
}

public sealed record TestScenario(
    [property: Description("Identificador do cenário: CT-01, CT-02...")] string Id,
    ScenarioType Type,
    string Title,
    [property: Description("Dado que...")] string Given,
    [property: Description("Quando...")] string When,
    [property: Description("Então...")] string Then,
    IReadOnlyList<string> RequirementIds);

public sealed record RequirementCoverage(string RequirementId, bool IsCovered, string Notes);
