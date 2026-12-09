using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DriveMate.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DriverPayoutRecordId",
                table: "Bookings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OwnerPayoutRecordId",
                table: "Bookings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Payouts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    Amount = table.Column<double>(type: "REAL", nullable: false),
                    Method = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Reference = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "TEXT", maxLength: 250, nullable: true),
                    PaidAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    PaidById = table.Column<string>(type: "TEXT", nullable: false),
                    PaidByName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payouts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Payouts_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_DriverPayoutRecordId",
                table: "Bookings",
                column: "DriverPayoutRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_OwnerPayoutRecordId",
                table: "Bookings",
                column: "OwnerPayoutRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_Payouts_PaidAt",
                table: "Payouts",
                column: "PaidAt");

            migrationBuilder.CreateIndex(
                name: "IX_Payouts_UserId",
                table: "Payouts",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_Payouts_DriverPayoutRecordId",
                table: "Bookings",
                column: "DriverPayoutRecordId",
                principalTable: "Payouts",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_Payouts_OwnerPayoutRecordId",
                table: "Bookings",
                column: "OwnerPayoutRecordId",
                principalTable: "Payouts",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_Payouts_DriverPayoutRecordId",
                table: "Bookings");

            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_Payouts_OwnerPayoutRecordId",
                table: "Bookings");

            migrationBuilder.DropTable(
                name: "Payouts");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_DriverPayoutRecordId",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_OwnerPayoutRecordId",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "DriverPayoutRecordId",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OwnerPayoutRecordId",
                table: "Bookings");
        }
    }
}
