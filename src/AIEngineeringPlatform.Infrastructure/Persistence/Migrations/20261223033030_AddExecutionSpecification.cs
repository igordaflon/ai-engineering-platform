using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AIEngineeringPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddExecutionSpecification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SpecContentHash",
                table: "Executions",
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SpecificationId",
                table: "Executions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Executions_SpecificationId",
                table: "Executions",
                column: "SpecificationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Executions_SpecificationId",
                table: "Executions");

            migrationBuilder.DropColumn(
                name: "SpecContentHash",
                table: "Executions");

            migrationBuilder.DropColumn(
                name: "SpecificationId",
                table: "Executions");
        }
    }
}
