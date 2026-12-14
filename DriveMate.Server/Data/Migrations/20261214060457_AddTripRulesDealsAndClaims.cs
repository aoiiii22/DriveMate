using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DriveMate.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTripRulesDealsAndClaims : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EarlyBirdPercent",
                table: "Vehicles",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "InsuranceExpires",
                table: "Vehicles",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InsuranceReminder",
                table: "Vehicles",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LastMinutePercent",
                table: "Vehicles",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "MaxDays",
                table: "Vehicles",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MinDays",
                table: "Vehicles",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "NoticeHours",
                table: "Vehicles",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RegistrationExpires",
                table: "Vehicles",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RegistrationReminder",
                table: "Vehicles",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DamagePaid",
                table: "Bookings",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "DealDiscount",
                table: "Bookings",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<string>(
                name: "DealKind",
                table: "Bookings",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<int>(
                name: "DealPercent",
                table: "Bookings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "DamageClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BookingId = table.Column<int>(type: "INTEGER", nullable: false),
                    Amount = table.Column<double>(type: "REAL", nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    PhotoIds = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    RenterNote = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    AdminNote = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    FinalAmount = table.Column<double>(type: "REAL", nullable: false),
                    FromDeposit = table.Column<double>(type: "REAL", nullable: false),
                    ToPay = table.Column<double>(type: "REAL", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    AnswerDueAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    RespondedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    PaidAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    PaymentMethod = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    OwnerPayoutRecordId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DamageClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DamageClaims_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DamageClaims_Payouts_OwnerPayoutRecordId",
                        column: x => x.OwnerPayoutRecordId,
                        principalTable: "Payouts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DamageClaims_BookingId",
                table: "DamageClaims",
                column: "BookingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DamageClaims_OwnerPayoutRecordId",
                table: "DamageClaims",
                column: "OwnerPayoutRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_DamageClaims_Status",
                table: "DamageClaims",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DamageClaims");

            migrationBuilder.DropColumn(
                name: "EarlyBirdPercent",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "InsuranceExpires",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "InsuranceReminder",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "LastMinutePercent",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "MaxDays",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "MinDays",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "NoticeHours",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "RegistrationExpires",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "RegistrationReminder",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "DamagePaid",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "DealDiscount",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "DealKind",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "DealPercent",
                table: "Bookings");
        }
    }
}
