using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DriveMate.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddHireChatAndRatings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CustomerReadAt",
                table: "DriverHires",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DriverComment",
                table: "DriverHires",
                type: "TEXT",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DriverReadAt",
                table: "DriverHires",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DriverStars",
                table: "DriverHires",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RatedAt",
                table: "DriverHires",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "HireMessages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DriverHireId = table.Column<int>(type: "INTEGER", nullable: false),
                    SenderId = table.Column<string>(type: "TEXT", nullable: false),
                    Body = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HireMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HireMessages_AspNetUsers_SenderId",
                        column: x => x.SenderId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HireMessages_DriverHires_DriverHireId",
                        column: x => x.DriverHireId,
                        principalTable: "DriverHires",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HireMessages_DriverHireId_CreatedAt",
                table: "HireMessages",
                columns: new[] { "DriverHireId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_HireMessages_SenderId",
                table: "HireMessages",
                column: "SenderId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HireMessages");

            migrationBuilder.DropColumn(
                name: "CustomerReadAt",
                table: "DriverHires");

            migrationBuilder.DropColumn(
                name: "DriverComment",
                table: "DriverHires");

            migrationBuilder.DropColumn(
                name: "DriverReadAt",
                table: "DriverHires");

            migrationBuilder.DropColumn(
                name: "DriverStars",
                table: "DriverHires");

            migrationBuilder.DropColumn(
                name: "RatedAt",
                table: "DriverHires");
        }
    }
}
