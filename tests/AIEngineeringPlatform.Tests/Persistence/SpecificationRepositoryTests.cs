using AIEngineeringPlatform.Core.Specifications;
using AIEngineeringPlatform.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static AIEngineeringPlatform.Tests.Specifications.SpecFixtures;

namespace AIEngineeringPlatform.Tests.Persistence;

/// <summary>Contra um SQLite em memória com as migrations reais, incluindo os triggers.</summary>
public sealed class SpecificationRepositoryTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var context = CreateContext();
        await context.Database.MigrateAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();

    [Fact]
    public async Task Round_trip_keeps_the_whole_aggregate()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var specification = Approved(Criticality.Medium);
        await using (var context = CreateContext())
        {
            await new SpecificationRepository(context).AddAsync(specification, cancellationToken);
        }

        await using var readContext = CreateContext();
        var loaded = await new SpecificationRepository(readContext).FindAsync(specification.Id, cancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(SpecificationStatus.Approved, loaded.Status);
        Assert.Equal(specification.ApprovedHash, loaded.ApprovedHash);
        Assert.True(loaded.CurrentRevision!.HasIntegrity());
        Assert.Equal(2, loaded.ValidApprovals.Count);
        Assert.Equal(specification.AuditEvents.Count, loaded.AuditEvents.Count);
        Assert.Equal("Exportar pedidos em CSV", loaded.CurrentRevision.Document.Title);
    }

    [Fact]
    public async Task Changes_to_a_loaded_spec_are_saved()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var specification = AwaitingApproval();
        await using (var context = CreateContext())
        {
            await new SpecificationRepository(context).AddAsync(specification, cancellationToken);
        }

        await using (var context = CreateContext())
        {
            var repository = new SpecificationRepository(context);
            var loaded = (await repository.FindAsync(specification.Id, cancellationToken))!;
            loaded.Approve(PlatformRole.TechLead, "De acordo.", TechLead, Policy);
            loaded.EditDocument(Document("Outro título"), "Ajuste de título", ProductOwner);
            await repository.SaveChangesAsync(cancellationToken);
        }

        await using var readContext = CreateContext();
        var reloaded = (await new SpecificationRepository(readContext).FindAsync(specification.Id, cancellationToken))!;
        Assert.Equal(SpecificationStatus.QualityReview, reloaded.Status);
        Assert.Equal(2, reloaded.Revisions.Count);
        Assert.NotNull(Assert.Single(reloaded.Approvals).InvalidatedAt);
    }

    [Fact]
    public async Task Concurrent_changes_are_refused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var specification = AwaitingApproval(Criticality.Medium);
        await using (var context = CreateContext())
        {
            await new SpecificationRepository(context).AddAsync(specification, cancellationToken);
        }

        await using var first = CreateContext();
        await using var second = CreateContext();
        var firstRepository = new SpecificationRepository(first);
        var secondRepository = new SpecificationRepository(second);
        var firstCopy = (await firstRepository.FindAsync(specification.Id, cancellationToken))!;
        var secondCopy = (await secondRepository.FindAsync(specification.Id, cancellationToken))!;

        firstCopy.Approve(PlatformRole.TechLead, "Ok.", TechLead, Policy);
        secondCopy.Approve(PlatformRole.TechLead, "Ok.", OtherTechLead, Policy);
        await firstRepository.SaveChangesAsync(cancellationToken);

        await Assert.ThrowsAsync<SpecificationConcurrencyException>(() => secondRepository.SaveChangesAsync(cancellationToken));
    }

    [Theory]
    [InlineData("UPDATE SpecAuditEvents SET Details = 'x'")]
    [InlineData("DELETE FROM SpecAuditEvents")]
    [InlineData("UPDATE SpecRevisions SET Content = 'adulterado'")]
    [InlineData("DELETE FROM SpecRevisions")]
    [InlineData("DELETE FROM SpecApprovals")]
    [InlineData("UPDATE SpecApprovals SET Comment = 'outro'")]
    [InlineData("UPDATE SpecApprovals SET Role = 'Security'")]
    public async Task Database_refuses_tampering(string sql)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using (var context = CreateContext())
        {
            await new SpecificationRepository(context).AddAsync(Approved(), cancellationToken);
        }

        await using var tamper = CreateContext();

        var exception = await Assert.ThrowsAsync<SqliteException>(() => tamper.Database.ExecuteSqlRawAsync(sql, cancellationToken));
        Assert.Equal(19, exception.SqliteErrorCode); // SQLITE_CONSTRAINT, levantado pelo RAISE(ABORT) do trigger.
    }

    [Fact]
    public async Task Lists_and_finds_active_specs()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var drafting = NewSpec();
        var approved = Approved();
        await using (var context = CreateContext())
        {
            var repository = new SpecificationRepository(context);
            await repository.AddAsync(drafting, cancellationToken);
            await repository.AddAsync(approved, cancellationToken);
        }

        await using var readContext = CreateContext();
        var reader = new SpecificationRepository(readContext);

        Assert.Equal([drafting.Id], await reader.ListAwaitingAgentAsync(10, cancellationToken));
        var summaries = await reader.ListAsync(10, [SpecificationStatus.Approved], cancellationToken);
        var summary = Assert.Single(summaries);
        Assert.Equal([PlatformRole.TechLead], summary.ValidApprovalRoles);
        Assert.NotNull(await reader.FindActiveByWorkItemAsync("KAN-7", cancellationToken));
    }

    private PlatformDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<PlatformDbContext>().UseSqlite(_connection).Options);
}
