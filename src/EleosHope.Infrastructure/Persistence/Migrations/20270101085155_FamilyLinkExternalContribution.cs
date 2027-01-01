using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FamilyLinkExternalContribution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Link",
                schema: "eleos",
                table: "case_reporters",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "case_external_contributions",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Link = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CareCaseId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_external_contributions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_case_external_contributions_care_cases_CareCaseId",
                        column: x => x.CareCaseId,
                        principalSchema: "eleos",
                        principalTable: "care_cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_case_external_contributions_ActorId",
                schema: "eleos",
                table: "case_external_contributions",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_case_external_contributions_CareCaseId",
                schema: "eleos",
                table: "case_external_contributions",
                column: "CareCaseId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "case_external_contributions",
                schema: "eleos");

            migrationBuilder.DropColumn(
                name: "Link",
                schema: "eleos",
                table: "case_reporters");
        }
    }
}
