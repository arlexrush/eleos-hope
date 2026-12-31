using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IncidentOntologySlice1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EventType",
                schema: "eleos",
                table: "care_cases",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "FoodWater");

            // Backfill: pre-ontology rows are layer Individual and
            // typed by inference from a recorded need, the same
            // mapping IncidentCatalog.InferFromNeeds applies to new
            // unclassified reports. Rows without needs keep FoodWater.
            migrationBuilder.Sql(
                """
                UPDATE eleos.care_cases AS c
                SET "EventType" = CASE n."Type"
                    WHEN 'Food' THEN 'FoodWater'
                    WHEN 'Water' THEN 'FoodWater'
                    WHEN 'Blanket' THEN 'ShelterClothingHygiene'
                    WHEN 'Clothing' THEN 'ShelterClothingHygiene'
                    WHEN 'Hygiene' THEN 'ShelterClothingHygiene'
                    WHEN 'Shower' THEN 'ShelterClothingHygiene'
                    WHEN 'Bed' THEN 'SleepShelter'
                    WHEN 'Shelter' THEN 'SleepShelter'
                    WHEN 'CoveredSpace' THEN 'SleepShelter'
                    WHEN 'Transport' THEN 'Transport'
                    WHEN 'Presence' THEN 'LonelinessCompany'
                    WHEN 'Accompaniment' THEN 'AccompanimentToAppointment'
                    WHEN 'Healthcare' THEN 'HealthcareSupport'
                    WHEN 'Electricity' THEN 'ElectricityCharging'
                    ELSE 'FoodWater' END
                FROM (SELECT DISTINCT ON ("CareCaseId") "CareCaseId", "Type"
                      FROM eleos.case_needs
                      ORDER BY "CareCaseId", "Id") AS n
                WHERE n."CareCaseId" = c."Id";
                """);

            migrationBuilder.AddColumn<string>(
                name: "Language",
                schema: "eleos",
                table: "care_cases",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "es");

            migrationBuilder.AddColumn<string>(
                name: "Layer",
                schema: "eleos",
                table: "care_cases",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Individual");

            migrationBuilder.CreateTable(
                name: "case_incident_variables",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TextValue = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    NumberValue = table.Column<double>(type: "double precision", nullable: true),
                    BoolValue = table.Column<bool>(type: "boolean", nullable: true),
                    CareCaseId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_incident_variables", x => x.Id);
                    table.ForeignKey(
                        name: "FK_case_incident_variables_care_cases_CareCaseId",
                        column: x => x.CareCaseId,
                        principalSchema: "eleos",
                        principalTable: "care_cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_care_cases_Layer_EventType",
                schema: "eleos",
                table: "care_cases",
                columns: new[] { "Layer", "EventType" });

            migrationBuilder.CreateIndex(
                name: "IX_case_incident_variables_CareCaseId_Key",
                schema: "eleos",
                table: "case_incident_variables",
                columns: new[] { "CareCaseId", "Key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "case_incident_variables",
                schema: "eleos");

            migrationBuilder.DropIndex(
                name: "IX_care_cases_Layer_EventType",
                schema: "eleos",
                table: "care_cases");

            migrationBuilder.DropColumn(
                name: "EventType",
                schema: "eleos",
                table: "care_cases");

            migrationBuilder.DropColumn(
                name: "Language",
                schema: "eleos",
                table: "care_cases");

            migrationBuilder.DropColumn(
                name: "Layer",
                schema: "eleos",
                table: "care_cases");
        }
    }
}
