using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DriveMate.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class MoveCarsToSanJose : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DriveMate operates in San Jose City only: every car is kept there and NAIA airport pick-up is off.
            // (Data only, no table changes. The old locations aren't kept, so Down can't restore them.)
            migrationBuilder.Sql("UPDATE Vehicles SET Location = 'San Jose City, Nueva Ecija', AirportFee = NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
