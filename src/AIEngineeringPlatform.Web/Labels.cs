using AIEngineeringPlatform.Core.Specifications;

namespace AIEngineeringPlatform.Web;

/// <summary>Os textos que o painel mostra para os valores do domínio.</summary>
internal static class Labels
{
    public static string Role(PlatformRole role) => role switch
    {
        PlatformRole.ProductOwner => "Product Owner",
        PlatformRole.TechLead => "Tech Lead",
        PlatformRole.Architecture => "Arquitetura",
        PlatformRole.Security => "Segurança",
        _ => role.ToString(),
    };
}
