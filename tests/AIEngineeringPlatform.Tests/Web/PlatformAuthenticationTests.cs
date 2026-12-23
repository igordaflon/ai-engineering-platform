using System.Security.Claims;
using AIEngineeringPlatform.Core.Specifications;
using AIEngineeringPlatform.Web.Authentication;

namespace AIEngineeringPlatform.Tests.Web;

public sealed class PlatformAuthenticationTests
{
    [Theory]
    [InlineData("/", "/")]
    [InlineData("/specs/123?aba=assinaturas", "/specs/123?aba=assinaturas")]
    [InlineData("//evil.example", "/")]
    [InlineData("/\\evil.example", "/")]
    [InlineData("https://evil.example/", "/")]
    [InlineData("evil.example", "/")]
    [InlineData("/specs\\..\\x", "/")]
    [InlineData("/a\r\nLocation: https://evil.example", "/")]
    [InlineData("", "/")]
    [InlineData(null, "/")]
    public void Return_url_only_points_inside_the_site(string? returnUrl, string expected) =>
        Assert.Equal(expected, PlatformAuthentication.LocalOrRoot(returnUrl));

    [Theory]
    [InlineData("http://localhost:5080", true)]
    [InlineData("https://127.0.0.1:7080", true)]
    [InlineData("http://[::1]:5080", true)]
    [InlineData("http://0.0.0.0:5080", false)]
    [InlineData("http://+:5080", false)]
    [InlineData("http://*:5080", false)]
    [InlineData("http://192.168.0.10:5080", false)]
    [InlineData("http://painel.empresa.local", false)]
    public void Development_mode_only_listens_on_this_machine(string address, bool expected) =>
        Assert.Equal(expected, LoopbackGuard.IsLoopback(address));

    [Fact]
    public void Actor_comes_from_object_id_name_and_app_roles()
    {
        var actor = Principal(("oid", "7c2f"), ("name", "Ana"), ("roles", "TechLead"), ("roles", "Security"), ("roles", "Admin")).ToActor();

        Assert.NotNull(actor);
        Assert.Equal("7c2f", actor.Id);
        Assert.Equal("Ana", actor.Name);
        Assert.Equal([PlatformRole.TechLead, PlatformRole.Security], actor.Roles.Order());
    }

    [Fact]
    public void Person_without_platform_role_is_not_an_actor() =>
        Assert.Null(Principal(("oid", "7c2f"), ("name", "Ana"), ("roles", "Admin")).ToActor());

    [Fact]
    public void Nobody_signs_in_as_the_platform() =>
        Assert.Null(Principal(("oid", SpecActor.SystemId), ("name", "Ana"), ("roles", "TechLead")).ToActor());

    [Fact]
    public void Anonymous_is_not_an_actor() =>
        Assert.Null(new ClaimsPrincipal(new ClaimsIdentity()).ToActor());

    [Fact]
    public void Development_users_never_collide_with_entra_ids()
    {
        Assert.All(DevelopmentUsers.All, user => Assert.StartsWith("dev-", user.Id));
        Assert.Equal(DevelopmentUsers.All.Count, DevelopmentUsers.All.Select(user => user.Id).Distinct().Count());
        Assert.Equal(2, DevelopmentUsers.All.Count(user => user.Roles is [PlatformRole.TechLead]));
    }

    private static ClaimsPrincipal Principal(params (string Type, string Value)[] claims) => new(new ClaimsIdentity(
        claims.Select(claim => new Claim(claim.Type, claim.Value)),
        "test",
        PlatformAuthentication.NameClaimType,
        PlatformAuthentication.RoleClaimType));
}
