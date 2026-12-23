using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.Specifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AIEngineeringPlatform.Infrastructure.Persistence;

internal sealed class PlatformDbContext(DbContextOptions<PlatformDbContext> options) : DbContext(options)
{
    public DbSet<Execution> Executions => Set<Execution>();

    public DbSet<Specification> Specifications => Set<Specification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlatformDbContext).Assembly);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // O SQLite não ordena DateTimeOffset; gravar em UTC mantém a ordenação no banco.
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<ExecutionStatus>().HaveConversion<string>().HaveMaxLength(20);

        // Enums da spec gravados como texto: o banco fica legível para auditoria.
        configurationBuilder.Properties<SpecificationStatus>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<Criticality>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<PlatformRole>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<ApprovalDecision>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<QuestionOrigin>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<SpecAuditKind>().HaveConversion<string>().HaveMaxLength(40);
    }

    private sealed class UtcDateTimeConverter() : ValueConverter<DateTimeOffset, DateTime>(
        value => value.UtcDateTime,
        value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)));
}
