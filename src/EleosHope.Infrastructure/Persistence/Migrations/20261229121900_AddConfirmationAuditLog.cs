using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConfirmationAuditLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Append-only audit of resource movement confirmations
            // (Arlex, 2026-12-29). One entry per real transition:
            // unique (CommitmentId, Kind) makes a duplicate
            // confirmation record impossible, and the trigger below
            // rejects UPDATE/DELETE at the database itself.
            migrationBuilder.CreateTable(
                name: "confirmation_audit_entries",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CommitmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: false),
                    OfferId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConfirmedByActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConfirmerRole = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PreviousStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    NewStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    NotificationEventId = table.Column<Guid>(type: "uuid", nullable: false),
                    NotificationKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    NotificationRecipientActorId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_confirmation_audit_entries", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_confirmation_audit_entries_CaseId_OccurredAt",
                schema: "eleos",
                table: "confirmation_audit_entries",
                columns: new[] { "CaseId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_confirmation_audit_entries_CommitmentId_Kind",
                schema: "eleos",
                table: "confirmation_audit_entries",
                columns: new[] { "CommitmentId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_confirmation_audit_entries_ConfirmedByActorId",
                schema: "eleos",
                table: "confirmation_audit_entries",
                column: "ConfirmedByActorId");

            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION eleos.reject_confirmation_audit_mutation()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'confirmation_audit_entries is append-only';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_confirmation_audit_append_only
                BEFORE UPDATE OR DELETE ON eleos.confirmation_audit_entries
                FOR EACH ROW EXECUTE FUNCTION eleos.reject_confirmation_audit_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_confirmation_audit_append_only
                    ON eleos.confirmation_audit_entries;
                DROP FUNCTION IF EXISTS eleos.reject_confirmation_audit_mutation();
                """);

            migrationBuilder.DropTable(
                name: "confirmation_audit_entries",
                schema: "eleos");
        }
    }
}
