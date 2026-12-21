using System.ComponentModel;
using AIEngineeringPlatform.Core.Workspaces;

namespace AIEngineeringPlatform.Core.FeatureDelivery;

[Description("Implementação feita na cópia de trabalho do repositório, ou proposta quando não há repositório.")]
public sealed record ImplementationResult(
    string Summary,
    IReadOnlyList<ImplementationStep> Steps,
    [property: Description("Classes, interfaces e componentes envolvidos.")] IReadOnlyList<CodeElement> Elements,
    [property: Description("Trechos centrais. Quando os arquivos foram alterados no repositório, pode ficar vazio.")]
    IReadOnlyList<CodeSample> CodeSamples,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<string> Impacts,
    [property: Description("Arquivos criados, alterados ou removidos. Vazio quando não há repositório.")]
    IReadOnlyList<ChangedFile>? ChangedFiles = null,
    [property: Description("Na rodada de correção, IDs dos achados da revisão tratados (CR-01...). Vazio fora dela.")]
    IReadOnlyList<string>? AddressedFindings = null);

public sealed record ChangedFile(
    [property: Description("Caminho relativo à raiz do repositório.")] string Path,
    FileChangeKind Kind,
    [property: Description("O que mudou e por quê.")] string Description);

public sealed record ImplementationStep(
    int Order,
    string Description,
    [property: Description("IDs dos requisitos atendidos pelo passo.")] IReadOnlyList<string> RequirementIds);

public sealed record CodeElement(
    string Name,
    [property: Description("Tipo do elemento: classe, interface, record, endpoint...")] string Kind,
    string Description);

public sealed record CodeSample(string Title, string Language, string Code);
