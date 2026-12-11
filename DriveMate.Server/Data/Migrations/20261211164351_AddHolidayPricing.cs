using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DriveMate.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddHolidayPricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "HolidayPercent",
                table: "Vehicles",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<double>(
                name: "HolidaySurcharge",
                table: "TripExtensions",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<int>(
                name: "HolidayPercent",
                table: "Bookings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<double>(
                name: "HolidaySurcharge",
                table: "Bookings",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HolidayPercent",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "HolidaySurcharge",
                table: "TripExtensions");

            migrationBuilder.DropColumn(
                name: "HolidayPercent",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "HolidaySurcharge",
                table: "Bookings");
        }
    }
}
