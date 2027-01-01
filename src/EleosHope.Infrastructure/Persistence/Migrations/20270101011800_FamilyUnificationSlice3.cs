using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FamilyUnificationSlice3 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PossibleDuplicateOfCaseId",
                schema: "eleos",
                table: "care_cases",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "case_reporters",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CareCaseId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_reporters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_case_reporters_care_cases_CareCaseId",
                        column: x => x.CareCaseId,
                        principalSchema: "eleos",
                        principalTable: "care_cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "case_unification_audit_entries",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Decision = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    RelatedCaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    IncomingReporterActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Evidence = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    AddedNeeds = table.Column<int>(type: "integer", nullable: false),
                    UpdatedNeeds = table.Column<int>(type: "integer", nullable: false),
                    AddedVariables = table.Column<int>(type: "integer", nullable: false),
                    ConflictingVariableKeys = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_unification_audit_entries", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_care_cases_PossibleDuplicateOfCaseId",
                schema: "eleos",
                table: "care_cases",
                column: "PossibleDuplicateOfCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_case_reporters_ActorId",
                schema: "eleos",
                table: "case_reporters",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_case_reporters_CareCaseId_ActorId",
                schema: "eleos",
                table: "case_reporters",
                columns: new[] { "CareCaseId", "ActorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_case_unification_audit_entries_CaseId_OccurredAt",
                schema: "eleos",
                table: "case_unification_audit_entries",
                columns: new[] { "CaseId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_case_unification_audit_entries_IncomingReporterActorId",
                schema: "eleos",
                table: "case_unification_audit_entries",
                column: "IncomingReporterActorId");

            // Backfill (Slice 3): every existing case gains its first
            // reporter row, so IsReporter covers old and new reports.
            migrationBuilder.Sql("""
                INSERT INTO eleos.case_reporters ("Id", "ActorId", "ReportedAt", "CareCaseId")
                SELECT gen_random_uuid(), c."ReportedByActorId", c."ReportedAt", c."Id"
                FROM eleos.care_cases AS c;
                """);

            // Append-only at the database itself, like the
            // confirmation audit: even raw SQL from the application
            // role cannot rewrite a unification decision.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION eleos.reject_case_unification_audit_mutation()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'case_unification_audit_entries is append-only';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_case_unification_audit_append_only
                BEFORE UPDATE OR DELETE ON eleos.case_unification_audit_entries
                FOR EACH ROW EXECUTE FUNCTION eleos.reject_case_unification_audit_mutation();
                """);

            migrationBuilder.CreateIndex(
                name: "IX_case_unification_audit_entries_RelatedCaseId",
                schema: "eleos",
                table: "case_unification_audit_entries",
                column: "RelatedCaseId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_case_unification_audit_append_only
                    ON eleos.case_unification_audit_entries;
                DROP FUNCTION IF EXISTS eleos.reject_case_unification_audit_mutation();
                """);

            migrationBuilder.DropTable(
                name: "case_reporters",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "case_unification_audit_entries",
                schema: "eleos");

            migrationBuilder.DropIndex(
                name: "IX_care_cases_PossibleDuplicateOfCaseId",
                schema: "eleos",
                table: "care_cases");

            migrationBuilder.DropColumn(
                name: "PossibleDuplicateOfCaseId",
                schema: "eleos",
                table: "care_cases");
        }
    }
}
