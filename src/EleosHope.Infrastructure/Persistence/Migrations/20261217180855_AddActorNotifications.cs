using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddActorNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "actor_notifications",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceEventId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    CommitmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    PublicArea = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    LegsJson = table.Column<string>(type: "jsonb", nullable: true),
                    ReservedQuantity = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_actor_notifications", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_actor_notifications_RecipientActorId_ReadAt_CreatedAt",
                schema: "eleos",
                table: "actor_notifications",
                columns: new[] { "RecipientActorId", "ReadAt", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_actor_notifications_SourceEventId",
                schema: "eleos",
                table: "actor_notifications",
                column: "SourceEventId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "actor_notifications",
                schema: "eleos");
        }
    }
}
