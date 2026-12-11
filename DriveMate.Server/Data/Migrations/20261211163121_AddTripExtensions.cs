using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DriveMate.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTripExtensions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "ExtensionsDriverPayout",
                table: "Bookings",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "ExtensionsOwnerPayout",
                table: "Bookings",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "ExtensionsPlatformFee",
                table: "Bookings",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "ExtensionsTotal",
                table: "Bookings",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.CreateTable(
                name: "TripExtensions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BookingId = table.Column<int>(type: "INTEGER", nullable: false),
                    OldEndDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    NewEndDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Days = table.Column<int>(type: "INTEGER", nullable: false),
                    VehicleCost = table.Column<double>(type: "REAL", nullable: false),
                    LongRentalDiscount = table.Column<double>(type: "REAL", nullable: false),
                    DriverCost = table.Column<double>(type: "REAL", nullable: false),
                    OutOfTownFee = table.Column<double>(type: "REAL", nullable: false),
                    Total = table.Column<double>(type: "REAL", nullable: false),
                    OwnerPayout = table.Column<double>(type: "REAL", nullable: false),
                    DriverPayout = table.Column<double>(type: "REAL", nullable: false),
                    PlatformFee = table.Column<double>(type: "REAL", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    OwnerAnsweredAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    DriverAnsweredAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    PaidAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    PaymentMethod = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    DeclineReason = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripExtensions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TripExtensions_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TripExtensions_BookingId",
                table: "TripExtensions",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_TripExtensions_Status_ExpiresAt",
                table: "TripExtensions",
                columns: new[] { "Status", "ExpiresAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TripExtensions");

            migrationBuilder.DropColumn(
                name: "ExtensionsDriverPayout",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "ExtensionsOwnerPayout",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "ExtensionsPlatformFee",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "ExtensionsTotal",
                table: "Bookings");
        }
    }
}
