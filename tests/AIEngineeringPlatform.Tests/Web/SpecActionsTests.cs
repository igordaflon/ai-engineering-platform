using System.Security.Claims;
using AIEngineeringPlatform.Agents;
using AIEngineeringPlatform.Core.Specifications;
using AIEngineeringPlatform.Infrastructure;
using AIEngineeringPlatform.Web.Authentication;
using AIEngineeringPlatform.Web.Specs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static AIEngineeringPlatform.Tests.Specifications.SpecFixtures;

namespace AIEngineeringPlatform.Tests.Web;

/// <summary>As decisões tomadas pelo painel, com o banco real: versão vista, login recente e o carimbo final.</summary>
public sealed class SpecActionsTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "aiep-tests", Guid.NewGuid().ToString("N"));
    private ServiceProvider _services = null!;

    public async ValueTask InitializeAsync()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AI:DefaultProvider"] = "Demo",
            ["Persistence:DatabasePath"] = Path.Combine(_root, "platform.db"),
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(configuration);
        services.AddSoftwareFeatureDelivery();
        services.AddSingleton(new AuthenticationSettings { Mode = AuthenticationMode.Development, RecentSignInMinutes = 10 });
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<SpecActions>();
        services.AddSingleton<SpecReader>();
        _services = services.BuildServiceProvider();
        await _services.InitializeInfrastructureAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private SpecActions Actions => _services.GetRequiredService<SpecActions>();

    [Fact]
    public async Task Tech_lead_signs_and_starts_the_revision_on_screen()
    {
        var specification = await SaveAsync(AwaitingApproval());

        await Actions.ApproveAsync(specification.Id, specification.Version, User(TechLead), PlatformRole.TechLead, "Conferi os critérios.");
        var approved = await LoadAsync(specification.Id);
        Assert.Equal(SpecificationStatus.Approved, approved.Status);

        await Actions.StartAsync(approved.Id, approved.Version, User(TechLead));
        var started = await LoadAsync(specification.Id);
        Assert.Equal(SpecificationStatus.InDevelopment, started.Status);
        Assert.Equal(TechLead.Id, started.StartedById);
    }

    [Fact]
    public async Task Signature_on_an_outdated_screen_is_refused()
    {
        var specification = await SaveAsync(AwaitingApproval());

        await Assert.ThrowsAsync<SpecificationConcurrencyException>(() =>
            Actions.ApproveAsync(specification.Id, specification.Version - 1, User(TechLead), PlatformRole.TechLead, "Ok."));
        Assert.Empty((await LoadAsync(specification.Id)).ValidApprovals);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-20)]
    [InlineData(30)]
    public async Task Signing_requires_a_recent_sign_in(int? minutesAgo)
    {
        var specification = await SaveAsync(AwaitingApproval());
        DateTimeOffset? signedInAt = minutesAgo is { } minutes ? DateTimeOffset.UtcNow.AddMinutes(minutes) : null;

        await Assert.ThrowsAsync<RecentSignInRequiredException>(() =>
            Actions.ApproveAsync(specification.Id, specification.Version, User(TechLead, signedInAt), PlatformRole.TechLead, "Ok."));
        await Assert.ThrowsAsync<RecentSignInRequiredException>(() =>
            Actions.RejectAsync(specification.Id, specification.Version, User(TechLead, signedInAt), PlatformRole.TechLead, "Não."));
        Assert.Empty((await LoadAsync(specification.Id)).Approvals);
    }

    [Fact]
    public async Task Starting_requires_a_recent_sign_in()
    {
        var specification = await SaveAsync(Approved());

        await Assert.ThrowsAsync<RecentSignInRequiredException>(() =>
            Actions.StartAsync(specification.Id, specification.Version, User(TechLead, DateTimeOffset.UtcNow.AddHours(-1))));
        Assert.Equal(SpecificationStatus.Approved, (await LoadAsync(specification.Id)).Status);
    }

    [Fact]
    public async Task Another_tech_lead_cannot_start_what_they_did_not_sign()
    {
        var specification = await SaveAsync(Approved());

        var error = await Assert.ThrowsAsync<SpecificationRuleException>(() =>
            Actions.StartAsync(specification.Id, specification.Version, User(OtherTechLead)));
        Assert.Contains("assinou", error.Message);
    }

    [Fact]
    public async Task Account_without_platform_role_cannot_act()
    {
        var specification = await SaveAsync(AwaitingApproval());
        var stranger = SpecActor.Person("x-1", "Sem papel");

        await Assert.ThrowsAsync<SpecificationRuleException>(() =>
            Actions.ApproveAsync(specification.Id, specification.Version, User(stranger), PlatformRole.TechLead, "Ok."));
    }

    [Fact]
    public async Task Editing_on_screen_creates_a_revision_and_drops_the_signatures()
    {
        var specification = await SaveAsync(Approved());
        var text = SpecText.Render(specification.CurrentRevision!.Document).Replace("# Riscos\n", "# Riscos\n- Arquivo grande demais.\n");
        var (document, errors) = SpecText.Parse(text);
        Assert.Empty(errors);

        await Actions.EditAsync(specification.Id, specification.Version, User(ProductOwner), document!, "Risco que faltava.");

        var edited = await LoadAsync(specification.Id);
        Assert.Equal(SpecificationStatus.QualityReview, edited.Status);
        Assert.Equal(2, edited.CurrentRevision!.Number);
        Assert.Empty(edited.ValidApprovals);
        Assert.Contains("Arquivo grande demais.", edited.CurrentRevision.Document.Risks);
    }

    [Fact]
    public async Task Reader_lists_and_details_what_the_page_shows()
    {
        var specification = await SaveAsync(AwaitingApproval(Criticality.Medium));
        var reader = _services.GetRequiredService<SpecReader>();

        var detail = await reader.GetAsync(specification.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(detail);
        Assert.Equal([PlatformRole.TechLead, PlatformRole.Architecture], detail.RequiredRoles.Order());
        Assert.Equal(detail.RequiredRoles.Order(), detail.MissingRoles.Order());
        Assert.False(detail.CanRetryDevelopment);
        Assert.Contains(await reader.ListAsync([SpecificationStatus.AwaitingApproval], TestContext.Current.CancellationToken),
            summary => summary.Id == specification.Id);
    }

    /// <summary>Uma pessoa que acabou de entrar.</summary>
    private static ClaimsPrincipal User(SpecActor actor) => User(actor, DateTimeOffset.UtcNow);

    /// <param name="signedInAt">Quando entrou. Nulo: o login não registrou a hora.</param>
    private static ClaimsPrincipal User(SpecActor actor, DateTimeOffset? signedInAt)
    {
        var claims = new List<Claim>
        {
            new(PlatformAuthentication.ObjectIdClaimType, actor.Id),
            new(PlatformAuthentication.NameClaimType, actor.Name),
        };
        claims.AddRange(actor.Roles.Select(role => new Claim(PlatformAuthentication.RoleClaimType, role.ToString())));
        if (signedInAt is { } at)
        {
            claims.Add(RecentSignIn.Claim(at));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test", PlatformAuthentication.NameClaimType, PlatformAuthentication.RoleClaimType));
    }

    private async Task<Specification> SaveAsync(Specification specification)
    {
        await using var scope = _services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ISpecificationRepository>();
        await repository.AddAsync(specification, TestContext.Current.CancellationToken);
        await repository.SaveChangesAsync(TestContext.Current.CancellationToken);
        return await LoadAsync(specification.Id);
    }

    private async Task<Specification> LoadAsync(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISpecificationRepository>().FindAsync(id, TestContext.Current.CancellationToken)
            ?? throw new InvalidOperationException("Spec não encontrada.");
    }
}
