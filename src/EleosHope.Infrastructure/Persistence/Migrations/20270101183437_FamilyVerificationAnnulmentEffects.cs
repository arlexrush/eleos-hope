using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FamilyVerificationAnnulmentEffects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "CareCaseId",
                schema: "eleos",
                table: "case_resources_at_scene",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "CareCaseId",
                schema: "eleos",
                table: "case_needs",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContributedUrgencyLevel",
                schema: "eleos",
                table: "case_external_contributions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UrgencyBeforeContribution",
                schema: "eleos",
                table: "case_external_contributions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UrgencyReasonBeforeContribution",
                schema: "eleos",
                table: "case_external_contributions",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "case_external_contribution_effects",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NeedId = table.Column<Guid>(type: "uuid", nullable: true),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DeclaredQuantity = table.Column<int>(type: "integer", nullable: false),
                    DeclaredNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedNeed = table.Column<bool>(type: "boolean", nullable: false),
                    PreviousQuantity = table.Column<int>(type: "integer", nullable: true),
                    NoteAdded = table.Column<bool>(type: "boolean", nullable: false),
                    ResourceAtSceneId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExternalFamilyContributionId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_external_contribution_effects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_case_external_contribution_effects_case_external_contributi~",
                        column: x => x.ExternalFamilyContributionId,
                        principalSchema: "eleos",
                        principalTable: "case_external_contributions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_case_external_contribution_effects_ExternalFamilyContributi~",
                schema: "eleos",
                table: "case_external_contribution_effects",
                column: "ExternalFamilyContributionId");

            migrationBuilder.CreateIndex(
                name: "IX_case_external_contribution_effects_NeedId",
                schema: "eleos",
                table: "case_external_contribution_effects",
                column: "NeedId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "case_external_contribution_effects",
                schema: "eleos");

            migrationBuilder.DropColumn(
                name: "ContributedUrgencyLevel",
                schema: "eleos",
                table: "case_external_contributions");

            migrationBuilder.DropColumn(
                name: "UrgencyBeforeContribution",
                schema: "eleos",
                table: "case_external_contributions");

            migrationBuilder.DropColumn(
                name: "UrgencyReasonBeforeContribution",
                schema: "eleos",
                table: "case_external_contributions");

            migrationBuilder.AlterColumn<Guid>(
                name: "CareCaseId",
                schema: "eleos",
                table: "case_resources_at_scene",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "CareCaseId",
                schema: "eleos",
                table: "case_needs",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");
        }
    }
}
