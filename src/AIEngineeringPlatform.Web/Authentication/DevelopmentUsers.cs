using AIEngineeringPlatform.Core.Specifications;

namespace AIEngineeringPlatform.Web.Authentication;

/// <summary>Um usuário fictício do modo de desenvolvimento.</summary>
internal sealed record DevelopmentUser(string Id, string Name, string Description, IReadOnlyList<PlatformRole> Roles);

/// <summary>
/// Pessoas fictícias para testar o fluxo inteiro numa máquina: a PO, dois Tech Leads (para a separação de
/// funções), Arquitetura, Segurança e alguém com dois papéis. Os ids começam com "dev-" e nunca colidem com
/// um object id do Entra ID, que é um GUID.
/// </summary>
internal static class DevelopmentUsers
{
    public static IReadOnlyList<DevelopmentUser> All { get; } =
    [
        new("dev-product-owner", "Paula (PO)", "Escreve a demanda, responde as perguntas e edita a spec.", [PlatformRole.ProductOwner]),
        new("dev-tech-lead", "Tiago (Tech Lead)", "Assina como Tech Lead e inicia o desenvolvimento.", [PlatformRole.TechLead]),
        new("dev-tech-lead-2", "Teresa (Tech Lead)", "Outro Tech Lead: assina, mas não pode iniciar o que outro assinou.", [PlatformRole.TechLead]),
        new("dev-architecture", "Arnaldo (Arquitetura)", "Assina specs de criticidade média e alta.", [PlatformRole.Architecture]),
        new("dev-security", "Sofia (Segurança)", "Assina specs de criticidade alta.", [PlatformRole.Security]),
        new(
            "dev-tech-lead-architecture",
            "Tânia (Tech Lead e Arquitetura)",
            "Tem dois papéis, mas só assina uma vez por spec.",
            [PlatformRole.TechLead, PlatformRole.Architecture]),
    ];

    public static DevelopmentUser? Find(string? id) => All.FirstOrDefault(user => user.Id == id);
}
