using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DriveMate.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTripChangesFinesAndTolls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DamageClaims_BookingId",
                table: "DamageClaims");

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "DamageClaims",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "Damage"); // claims filed before fines and tolls were all damage

            migrationBuilder.CreateTable(
                name: "TripChanges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BookingId = table.Column<int>(type: "INTEGER", nullable: false),
                    OldStart = table.Column<DateTime>(type: "TEXT", nullable: false),
                    OldEnd = table.Column<DateTime>(type: "TEXT", nullable: false),
                    NewStart = table.Column<DateTime>(type: "TEXT", nullable: false),
                    NewEnd = table.Column<DateTime>(type: "TEXT", nullable: false),
                    VehicleCost = table.Column<double>(type: "REAL", nullable: false),
                    LongRentalDiscount = table.Column<double>(type: "REAL", nullable: false),
                    HolidayPercent = table.Column<int>(type: "INTEGER", nullable: false),
                    HolidaySurcharge = table.Column<double>(type: "REAL", nullable: false),
                    WeekendPercent = table.Column<int>(type: "INTEGER", nullable: false),
                    WeekendSurcharge = table.Column<double>(type: "REAL", nullable: false),
                    DealKind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    DealPercent = table.Column<int>(type: "INTEGER", nullable: false),
                    DealDiscount = table.Column<double>(type: "REAL", nullable: false),
                    AddOnsCost = table.Column<double>(type: "REAL", nullable: false),
                    PromoDiscount = table.Column<double>(type: "REAL", nullable: false),
                    TotalPrice = table.Column<double>(type: "REAL", nullable: false),
                    OwnerPayout = table.Column<double>(type: "REAL", nullable: false),
                    PlatformFee = table.Column<double>(type: "REAL", nullable: false),
                    Difference = table.Column<double>(type: "REAL", nullable: false),
                    OwnerDifference = table.Column<double>(type: "REAL", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    AnsweredAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    PaidAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    PaymentMethod = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    DeclineReason = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TripChanges_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DamageClaims_BookingId",
                table: "DamageClaims",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_TripChanges_BookingId",
                table: "TripChanges",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_TripChanges_Status_ExpiresAt",
                table: "TripChanges",
                columns: new[] { "Status", "ExpiresAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TripChanges");

            migrationBuilder.DropIndex(
                name: "IX_DamageClaims_BookingId",
                table: "DamageClaims");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "DamageClaims");

            migrationBuilder.CreateIndex(
                name: "IX_DamageClaims_BookingId",
                table: "DamageClaims",
                column: "BookingId",
                unique: true);
        }
    }
}
