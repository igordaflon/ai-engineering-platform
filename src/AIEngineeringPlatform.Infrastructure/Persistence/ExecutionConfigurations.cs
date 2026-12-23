using AIEngineeringPlatform.Core.Executions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AIEngineeringPlatform.Infrastructure.Persistence;

internal sealed class ExecutionConfiguration : IEntityTypeConfiguration<Execution>
{
    public void Configure(EntityTypeBuilder<Execution> builder)
    {
        builder.ToTable("Executions");
        builder.HasKey(execution => execution.Id);
        builder.Property(execution => execution.Id).ValueGeneratedNever();
        builder.Property(execution => execution.WorkflowName).HasMaxLength(100);
        builder.Property(execution => execution.Repository).HasMaxLength(500);
        builder.Property(execution => execution.BranchName).HasMaxLength(200);
        builder.Property(execution => execution.WorkspacePath).HasMaxLength(500);
        builder.Property(execution => execution.CommitSha).HasMaxLength(64);
        builder.Property(execution => execution.WorkItemKey).HasMaxLength(50);
        builder.Property(execution => execution.PullRequestUrl).HasMaxLength(500);
        builder.Property(execution => execution.SpecContentHash).HasMaxLength(64);
        builder.HasIndex(execution => execution.SpecificationId);
        builder.Ignore(execution => execution.IsSimulated);
        builder.Ignore(execution => execution.Duration);
        builder.Ignore(execution => execution.TotalUsage);
        builder.HasIndex(execution => execution.CreatedAt);
        builder.HasMany(execution => execution.AgentExecutions)
            .WithOne()
            .HasForeignKey(agent => agent.ExecutionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(execution => execution.AgentExecutions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class AgentExecutionConfiguration : IEntityTypeConfiguration<AgentExecution>
{
    public void Configure(EntityTypeBuilder<AgentExecution> builder)
    {
        builder.ToTable("AgentExecutions");
        builder.HasKey(agent => agent.Id);

        // O Id nasce no domínio. Sem isto, o EF trataria uma etapa nova como alteração de uma existente.
        builder.Property(agent => agent.Id).ValueGeneratedNever();
        builder.Property(agent => agent.AgentId).HasMaxLength(50);
        builder.Property(agent => agent.Provider).HasMaxLength(50);
        builder.Property(agent => agent.Model).HasMaxLength(100);
        builder.Ignore(agent => agent.Duration);
        builder.HasIndex(agent => new { agent.ExecutionId, agent.Sequence }).IsUnique();
        builder.ComplexProperty(agent => agent.Usage, usage =>
        {
            usage.Property(value => value.InputTokens).HasColumnName("InputTokens");
            usage.Property(value => value.OutputTokens).HasColumnName("OutputTokens");
            usage.Property(value => value.TotalTokens).HasColumnName("TotalTokens");
            usage.Property(value => value.CacheReadTokens).HasColumnName("CacheReadTokens");
            usage.Property(value => value.CacheWriteTokens).HasColumnName("CacheWriteTokens");
            usage.Property(value => value.EstimatedCost).HasColumnName("EstimatedCost");
            usage.Ignore(value => value.IsAvailable);
        });
    }
}
