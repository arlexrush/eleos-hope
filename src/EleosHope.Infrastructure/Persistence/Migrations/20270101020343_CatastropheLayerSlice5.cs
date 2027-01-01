using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CatastropheLayerSlice5 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "external_prediction_alerts",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ExternalReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Phenomenon = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Headline = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Guidance = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Severity = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    territory_country = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    territory_region = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    territory_locality = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    territory_postal_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ValidFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ValidUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RegisteredByActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_external_prediction_alerts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_external_prediction_alerts_Severity",
                schema: "eleos",
                table: "external_prediction_alerts",
                column: "Severity");

            migrationBuilder.CreateIndex(
                name: "IX_external_prediction_alerts_SourceName_ExternalReference",
                schema: "eleos",
                table: "external_prediction_alerts",
                columns: new[] { "SourceName", "ExternalReference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_external_prediction_alerts_territory_locality",
                schema: "eleos",
                table: "external_prediction_alerts",
                column: "territory_locality");

            migrationBuilder.CreateIndex(
                name: "IX_external_prediction_alerts_ValidUntil",
                schema: "eleos",
                table: "external_prediction_alerts",
                column: "ValidUntil");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "external_prediction_alerts",
                schema: "eleos");
        }
    }
}
