using System.ComponentModel;
using AIEngineeringPlatform.Core.Workspaces;

namespace AIEngineeringPlatform.Core.FeatureDelivery;

/// <summary>
/// Verificação feita pela plataforma, e não por um agente: executa os comandos do projeto na cópia de
/// trabalho e lista os arquivos alterados. É a fonte confiável sobre o estado do código.
/// </summary>
[Description("Verificação executada pela plataforma após a implementação. É o estado real do código, não uma declaração de agente.")]
public sealed record VerificationResult(
    IReadOnlyList<CommandCheck> Checks,
    IReadOnlyList<FileChange> ChangedFiles)
{
    public bool Succeeded => Checks.All(check => check.Succeeded);
}

public sealed record CommandCheck(
    [property: Description("Nome do comando no projeto: build, test...")] string Name,
    string Command,
    bool Succeeded,
    int ExitCode,
    [property: Description("Final da saída do comando.")] string OutputTail);
