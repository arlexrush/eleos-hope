using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmergencyLayerSlice4 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "AttendingLayers",
                schema: "eleos",
                table: "providers",
                type: "text[]",
                nullable: false,
                defaultValueSql: "ARRAY['Individual','Family']::text[]");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "InstitutionalDecidedAt",
                schema: "eleos",
                table: "providers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InstitutionalDecidedByActorId",
                schema: "eleos",
                table: "providers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InstitutionalDecisionNote",
                schema: "eleos",
                table: "providers",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InstitutionalStatus",
                schema: "eleos",
                table: "providers",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "OfficialServiceKind",
                schema: "eleos",
                table: "providers",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "territory_country",
                schema: "eleos",
                table: "providers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "territory_locality",
                schema: "eleos",
                table: "providers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "territory_postal_code",
                schema: "eleos",
                table: "providers",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "territory_region",
                schema: "eleos",
                table: "providers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "territory_country",
                schema: "eleos",
                table: "care_cases",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "territory_locality",
                schema: "eleos",
                table: "care_cases",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "territory_postal_code",
                schema: "eleos",
                table: "care_cases",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "territory_region",
                schema: "eleos",
                table: "care_cases",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_providers_InstitutionalStatus",
                schema: "eleos",
                table: "providers",
                column: "InstitutionalStatus");

            migrationBuilder.CreateIndex(
                name: "IX_care_cases_territory_locality",
                schema: "eleos",
                table: "care_cases",
                column: "territory_locality");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_providers_InstitutionalStatus",
                schema: "eleos",
                table: "providers");

            migrationBuilder.DropIndex(
                name: "IX_care_cases_territory_locality",
                schema: "eleos",
                table: "care_cases");

            migrationBuilder.DropColumn(
                name: "AttendingLayers",
                schema: "eleos",
                table: "providers");

            migrationBuilder.DropColumn(
                name: "InstitutionalDecidedAt",
                schema: "eleos",
                table: "providers");

            migrationBuilder.DropColumn(
                name: "InstitutionalDecidedByActorId",
                schema: "eleos",
                table: "providers");

            migrationBuilder.DropColumn(
                name: "InstitutionalDecisionNote",
                schema: "eleos",
                table: "providers");

            migrationBuilder.DropColumn(
                name: "InstitutionalStatus",
                schema: "eleos",
                table: "providers");

            migrationBuilder.DropColumn(
                name: "OfficialServiceKind",
                schema: "eleos",
                table: "providers");

            migrationBuilder.DropColumn(
                name: "territory_country",
                schema: "eleos",
                table: "providers");

            migrationBuilder.DropColumn(
                name: "territory_locality",
                schema: "eleos",
                table: "providers");

            migrationBuilder.DropColumn(
                name: "territory_postal_code",
                schema: "eleos",
                table: "providers");

            migrationBuilder.DropColumn(
                name: "territory_region",
                schema: "eleos",
                table: "providers");

            migrationBuilder.DropColumn(
                name: "territory_country",
                schema: "eleos",
                table: "care_cases");

            migrationBuilder.DropColumn(
                name: "territory_locality",
                schema: "eleos",
                table: "care_cases");

            migrationBuilder.DropColumn(
                name: "territory_postal_code",
                schema: "eleos",
                table: "care_cases");

            migrationBuilder.DropColumn(
                name: "territory_region",
                schema: "eleos",
                table: "care_cases");
        }
    }
}
