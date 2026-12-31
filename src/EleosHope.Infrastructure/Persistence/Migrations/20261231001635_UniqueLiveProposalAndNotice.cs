using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UniqueLiveProposalAndNotice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Real failure 2026-12-31: duplicate live proposals and
            // duplicate notices already exist in the field database,
            // so clean them before the unique indexes or this
            // migration fails on exactly the data it must fix.
            // Notices: keep the earliest per (commitment, kind).
            migrationBuilder.Sql(
                """
                DELETE FROM eleos.actor_notifications n
                USING eleos.actor_notifications keep
                WHERE n."CommitmentId" IS NOT NULL
                  AND n."CommitmentId" = keep."CommitmentId"
                  AND n."Kind" = keep."Kind"
                  AND (n."CreatedAt", n."Id") > (keep."CreatedAt", keep."Id");
                """);
            // Live proposals: keep the earliest-expiring per
            // (case, offer); withdraw the rest as Expired and release
            // their reserved capacity.
            migrationBuilder.Sql(
                """
                WITH duplicates AS (
                    SELECT c."Id", c."OfferId", c."ReservedQuantity",
                           ROW_NUMBER() OVER (
                               PARTITION BY c."CaseId", c."OfferId"
                               ORDER BY c."ExpiresAt", c."Id") AS rn
                    FROM eleos.commitments c
                    WHERE c."Status" = 'Proposed'
                ), withdrawn AS (
                    UPDATE eleos.commitments c
                    SET "Status" = 'Expired'
                    FROM duplicates d
                    WHERE c."Id" = d."Id" AND d.rn > 1
                    RETURNING d."OfferId", d."ReservedQuantity"
                )
                UPDATE eleos.capacity_offers o
                SET capacity_reserved = GREATEST(0,
                    o.capacity_reserved - released.total)
                FROM (SELECT "OfferId", SUM("ReservedQuantity") AS total
                      FROM withdrawn GROUP BY "OfferId") released
                WHERE o."Id" = released."OfferId";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_commitments_CaseId_OfferId",
                schema: "eleos",
                table: "commitments",
                columns: new[] { "CaseId", "OfferId" },
                unique: true,
                filter: "\"Status\" = 'Proposed'");

            migrationBuilder.CreateIndex(
                name: "IX_actor_notifications_CommitmentId_Kind",
                schema: "eleos",
                table: "actor_notifications",
                columns: new[] { "CommitmentId", "Kind" },
                unique: true,
                filter: "\"CommitmentId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_commitments_CaseId_OfferId",
                schema: "eleos",
                table: "commitments");

            migrationBuilder.DropIndex(
                name: "IX_actor_notifications_CommitmentId_Kind",
                schema: "eleos",
                table: "actor_notifications");
        }
    }
}
