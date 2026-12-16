using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddActorApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing actors (invitation/bootstrap) are already approved.
            migrationBuilder.AddColumn<string>(
                name: "ApprovalStatus",
                schema: "eleos",
                table: "actors",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Approved");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DecidedAt",
                schema: "eleos",
                table: "actors",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DecidedByActorId",
                schema: "eleos",
                table: "actors",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RequestedAt",
                schema: "eleos",
                table: "actors",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_actors_ApprovalStatus",
                schema: "eleos",
                table: "actors",
                column: "ApprovalStatus");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_actors_ApprovalStatus",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "ApprovalStatus",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "DecidedAt",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "DecidedByActorId",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "RequestedAt",
                schema: "eleos",
                table: "actors");
        }
    }
}
