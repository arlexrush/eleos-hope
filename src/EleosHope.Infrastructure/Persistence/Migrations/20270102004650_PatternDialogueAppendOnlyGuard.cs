using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PatternDialogueAppendOnlyGuard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Append-only in PostgreSQL as well as EF (Copilot
            // PR #90), like the confirmation and unification
            // audit logs: raw SQL or EF bulk updates/deletes
            // cannot rewrite dialogue history behind the
            // ChangeTracker guard.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION eleos.reject_pattern_dialogue_mutation()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'pattern_dialogue_records is append-only';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_pattern_dialogue_append_only
                BEFORE UPDATE OR DELETE ON eleos.pattern_dialogue_records
                FOR EACH ROW EXECUTE FUNCTION eleos.reject_pattern_dialogue_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_pattern_dialogue_append_only
                    ON eleos.pattern_dialogue_records;
                DROP FUNCTION IF EXISTS eleos.reject_pattern_dialogue_mutation();
                """);
        }
    }
}
