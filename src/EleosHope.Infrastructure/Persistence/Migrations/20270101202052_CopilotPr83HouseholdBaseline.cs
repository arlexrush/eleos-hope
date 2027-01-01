using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CopilotPr83HouseholdBaseline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Version",
                schema: "eleos",
                table: "care_cases",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "case_household_declarations",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeclaredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    UrgencyLevel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    UrgencyReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CareCaseId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_household_declarations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_case_household_declarations_care_cases_CareCaseId",
                        column: x => x.CareCaseId,
                        principalSchema: "eleos",
                        principalTable: "care_cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_case_household_declarations_CareCaseId_Type",
                schema: "eleos",
                table: "case_household_declarations",
                columns: new[] { "CareCaseId", "Type" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "case_household_declarations",
                schema: "eleos");

            migrationBuilder.DropColumn(
                name: "Version",
                schema: "eleos",
                table: "care_cases");
        }
    }
}
