using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDutyLocationAndProviderAddress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Address",
                schema: "eleos",
                table: "provider_nodes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DutyLatitude",
                schema: "eleos",
                table: "actors",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DutyLocationConsentedAt",
                schema: "eleos",
                table: "actors",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DutyLocationExpiresAt",
                schema: "eleos",
                table: "actors",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DutyLocationUpdatedAt",
                schema: "eleos",
                table: "actors",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DutyLongitude",
                schema: "eleos",
                table: "actors",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_actors_DutyLocationExpiresAt",
                schema: "eleos",
                table: "actors",
                column: "DutyLocationExpiresAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_actors_DutyLocationExpiresAt",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "Address",
                schema: "eleos",
                table: "provider_nodes");

            migrationBuilder.DropColumn(
                name: "DutyLatitude",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "DutyLocationConsentedAt",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "DutyLocationExpiresAt",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "DutyLocationUpdatedAt",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "DutyLongitude",
                schema: "eleos",
                table: "actors");
        }
    }
}
