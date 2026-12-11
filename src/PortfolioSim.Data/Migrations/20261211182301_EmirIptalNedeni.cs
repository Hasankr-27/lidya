using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioSim.Data.Migrations
{
    /// <inheritdoc />
    public partial class EmirIptalNedeni : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IptalNedeni",
                table: "Emirler",
                type: "TEXT",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IptalNedeni",
                table: "Emirler");
        }
    }
}
