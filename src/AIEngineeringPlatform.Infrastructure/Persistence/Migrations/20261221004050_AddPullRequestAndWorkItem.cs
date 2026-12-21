using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AIEngineeringPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPullRequestAndWorkItem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PullRequestIsDraft",
                table: "Executions",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PullRequestUrl",
                table: "Executions",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkItemKey",
                table: "Executions",
                type: "TEXT",
                maxLength: 50,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PullRequestIsDraft",
                table: "Executions");

            migrationBuilder.DropColumn(
                name: "PullRequestUrl",
                table: "Executions");

            migrationBuilder.DropColumn(
                name: "WorkItemKey",
                table: "Executions");
        }
    }
}
