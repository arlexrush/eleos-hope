using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PatternDialogueRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pattern_dialogue_records",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MonitorActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    PublicArea = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    PatternSummary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Question = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Answer = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Outcome = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RelatedCaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pattern_dialogue_records", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_pattern_dialogue_records_MonitorActorId_RecordedAt",
                schema: "eleos",
                table: "pattern_dialogue_records",
                columns: new[] { "MonitorActorId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_pattern_dialogue_records_Outcome_RecordedAt",
                schema: "eleos",
                table: "pattern_dialogue_records",
                columns: new[] { "Outcome", "RecordedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pattern_dialogue_records",
                schema: "eleos");
        }
    }
}
