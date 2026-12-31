using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CatalogCardAndPickupVehicle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PickupAddress",
                schema: "eleos",
                table: "commitments",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PickupLatitude",
                schema: "eleos",
                table: "commitments",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PickupLongitude",
                schema: "eleos",
                table: "commitments",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Vehicle",
                schema: "eleos",
                table: "commitments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "eleos",
                table: "capacity_offers",
                type: "character varying(600)",
                maxLength: 600,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImageKey",
                schema: "eleos",
                table: "capacity_offers",
                type: "character varying(121)",
                maxLength: 121,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Title",
                schema: "eleos",
                table: "capacity_offers",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PickupAddress",
                schema: "eleos",
                table: "commitments");

            migrationBuilder.DropColumn(
                name: "PickupLatitude",
                schema: "eleos",
                table: "commitments");

            migrationBuilder.DropColumn(
                name: "PickupLongitude",
                schema: "eleos",
                table: "commitments");

            migrationBuilder.DropColumn(
                name: "Vehicle",
                schema: "eleos",
                table: "commitments");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "eleos",
                table: "capacity_offers");

            migrationBuilder.DropColumn(
                name: "ImageKey",
                schema: "eleos",
                table: "capacity_offers");

            migrationBuilder.DropColumn(
                name: "Title",
                schema: "eleos",
                table: "capacity_offers");
        }
    }
}
