using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTelegramNotificationChannel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "TelegramChatId",
                schema: "eleos",
                table: "actors",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TelegramLinkCodeExpiresAt",
                schema: "eleos",
                table: "actors",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TelegramLinkCodeHash",
                schema: "eleos",
                table: "actors",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TelegramLinkedAt",
                schema: "eleos",
                table: "actors",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_actors_TelegramChatId",
                schema: "eleos",
                table: "actors",
                column: "TelegramChatId",
                unique: true,
                filter: "\"TelegramChatId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_actors_TelegramLinkCodeHash",
                schema: "eleos",
                table: "actors",
                column: "TelegramLinkCodeHash");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_actors_TelegramChatId",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropIndex(
                name: "IX_actors_TelegramLinkCodeHash",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "TelegramChatId",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "TelegramLinkCodeExpiresAt",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "TelegramLinkCodeHash",
                schema: "eleos",
                table: "actors");

            migrationBuilder.DropColumn(
                name: "TelegramLinkedAt",
                schema: "eleos",
                table: "actors");
        }
    }
}
