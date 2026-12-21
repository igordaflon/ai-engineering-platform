using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AIEngineeringPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCacheTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "CacheReadTokens",
                table: "AgentExecutions",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CacheWriteTokens",
                table: "AgentExecutions",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CacheReadTokens",
                table: "AgentExecutions");

            migrationBuilder.DropColumn(
                name: "CacheWriteTokens",
                table: "AgentExecutions");
        }
    }
}
