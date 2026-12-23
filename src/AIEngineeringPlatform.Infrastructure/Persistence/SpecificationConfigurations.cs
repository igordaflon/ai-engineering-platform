using AIEngineeringPlatform.Core.Specifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AIEngineeringPlatform.Infrastructure.Persistence;

internal sealed class SpecificationConfiguration : IEntityTypeConfiguration<Specification>
{
    public void Configure(EntityTypeBuilder<Specification> builder)
    {
        builder.ToTable("Specifications");
        builder.HasKey(specification => specification.Id);
        builder.Property(specification => specification.Id).ValueGeneratedNever();
        builder.Property(specification => specification.WorkItemKey).HasMaxLength(50);
        builder.Property(specification => specification.WorkItemUrl).HasMaxLength(500);
        builder.Property(specification => specification.SourceTitle).HasMaxLength(500);
        builder.Property(specification => specification.SourceHash).HasMaxLength(64);
        builder.Property(specification => specification.Repository).HasMaxLength(500);
        builder.Property(specification => specification.ApprovedHash).HasMaxLength(64);
        builder.Property(specification => specification.StartedById).HasMaxLength(100);
        builder.Property(specification => specification.StartedByName).HasMaxLength(200);

        // Duas pessoas alterando a mesma spec: a segunda gravação falha, em vez de sobrescrever a primeira.
        builder.Property(specification => specification.Version).IsConcurrencyToken();

        builder.Ignore(specification => specification.CurrentRevision);
        builder.Ignore(specification => specification.OpenQuestions);
        builder.Ignore(specification => specification.ValidApprovals);
        builder.Ignore(specification => specification.IsAwaitingAgent);
        builder.Ignore(specification => specification.SourceAcceptanceCriteria);

        builder.HasIndex(specification => specification.WorkItemKey);
        builder.HasIndex(specification => new { specification.Status, specification.UpdatedAt });

        Children(builder.HasMany(specification => specification.Revisions).WithOne().HasForeignKey(item => item.SpecificationId));
        Children(builder.HasMany(specification => specification.Questions).WithOne().HasForeignKey(item => item.SpecificationId));
        Children(builder.HasMany(specification => specification.QualityReports).WithOne().HasForeignKey(item => item.SpecificationId));
        Children(builder.HasMany(specification => specification.Approvals).WithOne().HasForeignKey(item => item.SpecificationId));
        Children(builder.HasMany(specification => specification.AuditEvents).WithOne().HasForeignKey(item => item.SpecificationId));

        builder.Navigation(specification => specification.Revisions).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(specification => specification.Questions).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(specification => specification.QualityReports).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(specification => specification.Approvals).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(specification => specification.AuditEvents).UsePropertyAccessMode(PropertyAccessMode.Field);
    }

    /// <summary>Specs nunca são apagadas, e a auditoria recusa DELETE: nada de cascata.</summary>
    private static void Children<T>(ReferenceCollectionBuilder<Specification, T> relation)
        where T : class => relation.OnDelete(DeleteBehavior.Restrict);
}

internal sealed class SpecRevisionConfiguration : IEntityTypeConfiguration<SpecRevision>
{
    public void Configure(EntityTypeBuilder<SpecRevision> builder)
    {
        builder.ToTable("SpecRevisions");
        builder.HasKey(revision => revision.Id);
        builder.Property(revision => revision.Id).ValueGeneratedNever();
        builder.Property(revision => revision.ContentHash).HasMaxLength(64);
        builder.Property(revision => revision.AuthorId).HasMaxLength(100);
        builder.Property(revision => revision.AuthorName).HasMaxLength(200);
        builder.Property(revision => revision.Reason).HasMaxLength(1000);
        builder.Ignore(revision => revision.Document);
        builder.HasIndex(revision => new { revision.SpecificationId, revision.Number }).IsUnique();
    }
}

internal sealed class ClarificationQuestionConfiguration : IEntityTypeConfiguration<ClarificationQuestion>
{
    public void Configure(EntityTypeBuilder<ClarificationQuestion> builder)
    {
        builder.ToTable("SpecQuestions");
        builder.HasKey(question => question.Id);
        builder.Property(question => question.Id).ValueGeneratedNever();
        builder.Property(question => question.AnsweredById).HasMaxLength(100);
        builder.Property(question => question.AnsweredByName).HasMaxLength(200);
        builder.Ignore(question => question.IsOpen);
        builder.HasIndex(question => question.SpecificationId);
    }
}

internal sealed class QualityReportConfiguration : IEntityTypeConfiguration<QualityReport>
{
    public void Configure(EntityTypeBuilder<QualityReport> builder)
    {
        builder.ToTable("SpecQualityReports");
        builder.HasKey(report => report.Id);
        builder.Property(report => report.Id).ValueGeneratedNever();
        builder.Ignore(report => report.Findings);
        builder.HasIndex(report => report.SpecificationId);
    }
}

internal sealed class SpecApprovalConfiguration : IEntityTypeConfiguration<SpecApproval>
{
    public void Configure(EntityTypeBuilder<SpecApproval> builder)
    {
        builder.ToTable("SpecApprovals");
        builder.HasKey(approval => approval.Id);
        builder.Property(approval => approval.Id).ValueGeneratedNever();
        builder.Property(approval => approval.ContentHash).HasMaxLength(64);
        builder.Property(approval => approval.UserId).HasMaxLength(100);
        builder.Property(approval => approval.UserName).HasMaxLength(200);
        builder.Property(approval => approval.InvalidationReason).HasMaxLength(500);
        builder.HasIndex(approval => approval.SpecificationId);
    }
}

internal sealed class SpecAuditEventConfiguration : IEntityTypeConfiguration<SpecAuditEvent>
{
    public void Configure(EntityTypeBuilder<SpecAuditEvent> builder)
    {
        builder.ToTable("SpecAuditEvents");
        builder.HasKey(audit => audit.Id);
        builder.Property(audit => audit.Id).ValueGeneratedNever();
        builder.Property(audit => audit.ActorId).HasMaxLength(100);
        builder.Property(audit => audit.ActorName).HasMaxLength(200);
        builder.HasIndex(audit => new { audit.SpecificationId, audit.Sequence }).IsUnique();
    }
}
