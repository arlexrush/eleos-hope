using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddResourceDepartureArrivalConfirmations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ArrivalConfirmedAt",
                schema: "eleos",
                table: "commitments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DepartureConfirmedAt",
                schema: "eleos",
                table: "commitments",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ArrivalConfirmedAt",
                schema: "eleos",
                table: "commitments");

            migrationBuilder.DropColumn(
                name: "DepartureConfirmedAt",
                schema: "eleos",
                table: "commitments");
        }
    }
}
