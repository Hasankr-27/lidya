using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioSim.Data.Migrations
{
    /// <inheritdoc />
    public partial class FiyatKaynagiVeTuru : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Kaynak",
                table: "FiyatGecmisi",
                type: "TEXT",
                maxLength: 60,
                nullable: false,
                defaultValue: "Canlı");

            migrationBuilder.AddColumn<string>(
                name: "Tur",
                table: "FiyatGecmisi",
                type: "TEXT",
                nullable: false,
                defaultValue: "Dakikalik");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Kaynak",
                table: "FiyatGecmisi");

            migrationBuilder.DropColumn(
                name: "Tur",
                table: "FiyatGecmisi");
        }
    }
}
