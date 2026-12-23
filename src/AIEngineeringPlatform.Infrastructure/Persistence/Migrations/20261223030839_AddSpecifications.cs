using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AIEngineeringPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSpecifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Specifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WorkItemKey = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    WorkItemUrl = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    SourceTitle = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    SourceDescription = table.Column<string>(type: "TEXT", nullable: false),
                    SourceAcceptanceCriteriaJson = table.Column<string>(type: "TEXT", nullable: false),
                    SourceHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Repository = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    FailedStatus = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    FailureMessage = table.Column<string>(type: "TEXT", nullable: true),
                    SuggestedCriticality = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    Criticality = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    CriticalityJustification = table.Column<string>(type: "TEXT", nullable: true),
                    QualityRounds = table.Column<int>(type: "INTEGER", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ApprovedHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    StartedById = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    StartedByName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    StartedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ExecutionId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Specifications", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SpecApprovals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SpecificationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RevisionNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    ContentHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Role = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Decision = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    UserId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    UserName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Comment = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    InvalidatedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    InvalidationReason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpecApprovals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SpecApprovals_Specifications_SpecificationId",
                        column: x => x.SpecificationId,
                        principalTable: "Specifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SpecAuditEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SpecificationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    ActorId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    ActorName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    RevisionNumber = table.Column<int>(type: "INTEGER", nullable: true),
                    Details = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpecAuditEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SpecAuditEvents_Specifications_SpecificationId",
                        column: x => x.SpecificationId,
                        principalTable: "Specifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SpecQualityReports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SpecificationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RevisionNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    Round = table.Column<int>(type: "INTEGER", nullable: false),
                    Passed = table.Column<bool>(type: "INTEGER", nullable: false),
                    FindingsJson = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpecQualityReports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SpecQualityReports_Specifications_SpecificationId",
                        column: x => x.SpecificationId,
                        principalTable: "Specifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SpecQuestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SpecificationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RevisionNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    Origin = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Text = table.Column<string>(type: "TEXT", nullable: false),
                    Answer = table.Column<string>(type: "TEXT", nullable: true),
                    AnsweredById = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    AnsweredByName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    AnsweredAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpecQuestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SpecQuestions_Specifications_SpecificationId",
                        column: x => x.SpecificationId,
                        principalTable: "Specifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SpecRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SpecificationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Number = table.Column<int>(type: "INTEGER", nullable: false),
                    Content = table.Column<string>(type: "TEXT", nullable: false),
                    ContentHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    AuthorId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    AuthorName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Reason = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpecRevisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SpecRevisions_Specifications_SpecificationId",
                        column: x => x.SpecificationId,
                        principalTable: "Specifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SpecApprovals_SpecificationId",
                table: "SpecApprovals",
                column: "SpecificationId");

            migrationBuilder.CreateIndex(
                name: "IX_SpecAuditEvents_SpecificationId_Sequence",
                table: "SpecAuditEvents",
                columns: new[] { "SpecificationId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Specifications_Status_UpdatedAt",
                table: "Specifications",
                columns: new[] { "Status", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Specifications_WorkItemKey",
                table: "Specifications",
                column: "WorkItemKey");

            migrationBuilder.CreateIndex(
                name: "IX_SpecQualityReports_SpecificationId",
                table: "SpecQualityReports",
                column: "SpecificationId");

            migrationBuilder.CreateIndex(
                name: "IX_SpecQuestions_SpecificationId",
                table: "SpecQuestions",
                column: "SpecificationId");

            migrationBuilder.CreateIndex(
                name: "IX_SpecRevisions_SpecificationId_Number",
                table: "SpecRevisions",
                columns: new[] { "SpecificationId", "Number" },
                unique: true);

            // O que foi assinado e o que foi auditado não muda depois de gravado, nem por quem tem acesso ao banco
            // pela aplicação. Os triggers recusam a alteração no próprio SQLite.
            migrationBuilder.Sql("""
                CREATE TRIGGER SpecAuditEvents_NoUpdate BEFORE UPDATE ON SpecAuditEvents
                BEGIN SELECT RAISE(ABORT, 'A auditoria da spec não pode ser alterada.'); END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER SpecAuditEvents_NoDelete BEFORE DELETE ON SpecAuditEvents
                BEGIN SELECT RAISE(ABORT, 'A auditoria da spec não pode ser apagada.'); END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER SpecRevisions_NoUpdate BEFORE UPDATE ON SpecRevisions
                BEGIN SELECT RAISE(ABORT, 'Uma revisão da spec não pode ser alterada.'); END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER SpecRevisions_NoDelete BEFORE DELETE ON SpecRevisions
                BEGIN SELECT RAISE(ABORT, 'Uma revisão da spec não pode ser apagada.'); END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER SpecApprovals_NoDelete BEFORE DELETE ON SpecApprovals
                BEGIN SELECT RAISE(ABORT, 'Uma assinatura não pode ser apagada.'); END;
                """);
            // Numa assinatura, só a invalidação pode ser registrada, e uma única vez.
            migrationBuilder.Sql("""
                CREATE TRIGGER SpecApprovals_OnlyInvalidate BEFORE UPDATE ON SpecApprovals
                WHEN OLD.InvalidatedAt IS NOT NULL
                  OR NEW.Id IS NOT OLD.Id OR NEW.SpecificationId IS NOT OLD.SpecificationId
                  OR NEW.RevisionNumber IS NOT OLD.RevisionNumber OR NEW.ContentHash IS NOT OLD.ContentHash
                  OR NEW.Role IS NOT OLD.Role OR NEW.Decision IS NOT OLD.Decision
                  OR NEW.UserId IS NOT OLD.UserId OR NEW.UserName IS NOT OLD.UserName
                  OR NEW.Comment IS NOT OLD.Comment OR NEW.CreatedAt IS NOT OLD.CreatedAt
                BEGIN SELECT RAISE(ABORT, 'Uma assinatura só pode ser invalidada.'); END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SpecApprovals");

            migrationBuilder.DropTable(
                name: "SpecAuditEvents");

            migrationBuilder.DropTable(
                name: "SpecQualityReports");

            migrationBuilder.DropTable(
                name: "SpecQuestions");

            migrationBuilder.DropTable(
                name: "SpecRevisions");

            migrationBuilder.DropTable(
                name: "Specifications");
        }
    }
}
