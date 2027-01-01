using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FamilyMemberVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VerificationDecidedAt",
                schema: "eleos",
                table: "case_external_contributions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VerificationDecidedByActorId",
                schema: "eleos",
                table: "case_external_contributions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VerificationRequestedAt",
                schema: "eleos",
                table: "case_external_contributions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerificationStatus",
                schema: "eleos",
                table: "case_external_contributions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "NotRequested");

            migrationBuilder.CreateIndex(
                name: "IX_case_external_contributions_VerificationStatus",
                schema: "eleos",
                table: "case_external_contributions",
                column: "VerificationStatus");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_case_external_contributions_VerificationStatus",
                schema: "eleos",
                table: "case_external_contributions");

            migrationBuilder.DropColumn(
                name: "VerificationDecidedAt",
                schema: "eleos",
                table: "case_external_contributions");

            migrationBuilder.DropColumn(
                name: "VerificationDecidedByActorId",
                schema: "eleos",
                table: "case_external_contributions");

            migrationBuilder.DropColumn(
                name: "VerificationRequestedAt",
                schema: "eleos",
                table: "case_external_contributions");

            migrationBuilder.DropColumn(
                name: "VerificationStatus",
                schema: "eleos",
                table: "case_external_contributions");
        }
    }
}
