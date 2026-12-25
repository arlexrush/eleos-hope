using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VolunteerDoubleAttributeEleosCoordinador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Data-only backfill (Arlex, 2026-12-19). Schema is unchanged:
            // Role stays text, only its values change.
            // 1) Legacy single-attribute volunteers gain both attributes.
            migrationBuilder.Sql(
                "UPDATE eleos.actors SET \"Role\" = 'Volunteer' " +
                "WHERE \"Role\" IN ('Monitor', 'Provider');");
            // 2) The coordinating software identity is Eleos_Coordinador,
            //    not a human "Coordinator" role.
            migrationBuilder.Sql(
                "UPDATE eleos.actors SET \"Role\" = 'Eleos_Coordinador' " +
                "WHERE \"Role\" = 'Coordinator';");
            migrationBuilder.Sql(
                "DO $$ BEGIN " +
                "IF to_regclass('identity.\"Invitations\"') IS NOT NULL THEN " +
                "UPDATE identity.\"Invitations\" SET \"Role\" = 'Eleos_Coordinador' WHERE \"Role\" = 'Coordinator'; " +
                "UPDATE identity.\"Invitations\" SET \"Role\" = 'Volunteer' WHERE \"Role\" IN ('Monitor', 'Provider'); " +
                "END IF; END $$;");
            // 3) Every volunteer (and Eleos_Coordinador) without a provider
            //    profile gets the empty one registration now creates, so
            //    publishing capacity needs no extra step. Idempotent via
            //    NOT EXISTS + the unique ActorId index.
            migrationBuilder.Sql(
                "INSERT INTO eleos.providers (\"Id\", \"ActorId\", \"Kind\", \"DisplayName\") " +
                "SELECT gen_random_uuid(), a.\"Id\", 'Person', " +
                "COALESCE(NULLIF(a.\"Organization\", ''), a.\"DisplayName\") " +
                "FROM eleos.actors a " +
                "WHERE a.\"Role\" IN ('Volunteer', 'Eleos_Coordinador') " +
                "AND NOT EXISTS (SELECT 1 FROM eleos.providers p WHERE p.\"ActorId\" = a.\"Id\");");
            // 4) Active volunteer mandates carry the union of both
            //    attributes' scopes (never coordination:manage).
            migrationBuilder.Sql(
                "UPDATE eleos.agent_mandates m SET \"Scopes\" = (" +
                "SELECT array_agg(DISTINCT s) FROM unnest(m.\"Scopes\" || ARRAY[" +
                "'cases:report','cases:read-own','capacity:publish'," +
                "'commitments:respond','situation:read-aggregate']) AS s) " +
                "FROM eleos.actors a WHERE a.\"Id\" = m.\"ActorId\" " +
                "AND m.\"RevokedAt\" IS NULL AND a.\"Role\" = 'Volunteer';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Best-effort reverse: the double attribute cannot tell a
            // former Monitor from a former Provider, so volunteers go
            // back to Monitor; empty provider profiles created by Up are
            // removed only when they hold no offers/nodes/transport.
            migrationBuilder.Sql(
                "DELETE FROM eleos.providers p USING eleos.actors a " +
                "WHERE p.\"ActorId\" = a.\"Id\" AND a.\"Role\" = 'Volunteer' " +
                "AND NOT EXISTS (SELECT 1 FROM eleos.capacity_offers o WHERE o.\"ProviderId\" = p.\"Id\") " +
                "AND NOT EXISTS (SELECT 1 FROM eleos.provider_nodes n WHERE n.\"ProviderId\" = p.\"Id\") " +
                "AND NOT EXISTS (SELECT 1 FROM eleos.transport_offers t WHERE t.\"ProviderId\" = p.\"Id\");");
            migrationBuilder.Sql(
                "UPDATE eleos.actors SET \"Role\" = 'Monitor' WHERE \"Role\" = 'Volunteer';");
            migrationBuilder.Sql(
                "UPDATE eleos.actors SET \"Role\" = 'Coordinator' " +
                "WHERE \"Role\" = 'Eleos_Coordinador';");
            migrationBuilder.Sql(
                "DO $$ BEGIN " +
                "IF to_regclass('identity.\"Invitations\"') IS NOT NULL THEN " +
                "UPDATE identity.\"Invitations\" SET \"Role\" = 'Coordinator' WHERE \"Role\" = 'Eleos_Coordinador'; " +
                "UPDATE identity.\"Invitations\" SET \"Role\" = 'Monitor' WHERE \"Role\" = 'Volunteer'; " +
                "END IF; END $$;");
        }
    }
}
