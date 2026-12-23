using AIEngineeringPlatform.Core.Specifications;

namespace AIEngineeringPlatform.Core.Configuration;

/// <summary>
/// Política de aprovação das specs (seção "Approval"). Fica na configuração da plataforma, e não no
/// repositório alvo: quem tem commit no projeto não pode afrouxar o gate.
/// </summary>
public sealed class ApprovalOptions
{
    public const string SectionName = "Approval";

    /// <summary>
    /// Papéis que assinam cada criticidade. Vazio, vale <see cref="ApprovalPolicy.Default"/>. Sem valores padrão
    /// aqui de propósito: o binder da configuração acrescentaria os itens configurados aos padrão.
    /// </summary>
    public Dictionary<Criticality, List<PlatformRole>> RequiredRoles { get; set; } = [];

    /// <summary>Quantas vezes o quality pode reprovar antes de a spec ir para "Precisa de atenção".</summary>
    public int MaxQualityRounds { get; set; } = ApprovalPolicy.DefaultMaxQualityRounds;
}
