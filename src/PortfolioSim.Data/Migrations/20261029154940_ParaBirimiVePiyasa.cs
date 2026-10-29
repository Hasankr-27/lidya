using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioSim.Data.Migrations
{
    /// <inheritdoc />
    public partial class ParaBirimiVePiyasa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GuncelFiyat",
                table: "Varliklar");

            migrationBuilder.RenameColumn(
                name: "SahipAdi",
                table: "Hesaplar",
                newName: "Ad");

            migrationBuilder.AddColumn<string>(
                name: "ParaBirimi",
                table: "Varliklar",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Piyasa",
                table: "Varliklar",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "Komisyon",
                table: "Islemler",
                type: "TEXT",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "Tutar",
                table: "Islemler",
                type: "TEXT",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ParaBirimi",
                table: "Hesaplar",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_Islemler_EmirId",
                table: "Islemler",
                column: "EmirId");

            migrationBuilder.AddForeignKey(
                name: "FK_Islemler_Emirler_EmirId",
                table: "Islemler",
                column: "EmirId",
                principalTable: "Emirler",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Islemler_Emirler_EmirId",
                table: "Islemler");

            migrationBuilder.DropIndex(
                name: "IX_Islemler_EmirId",
                table: "Islemler");

            migrationBuilder.DropColumn(
                name: "ParaBirimi",
                table: "Varliklar");

            migrationBuilder.DropColumn(
                name: "Piyasa",
                table: "Varliklar");

            migrationBuilder.DropColumn(
                name: "Komisyon",
                table: "Islemler");

            migrationBuilder.DropColumn(
                name: "Tutar",
                table: "Islemler");

            migrationBuilder.DropColumn(
                name: "ParaBirimi",
                table: "Hesaplar");

            migrationBuilder.RenameColumn(
                name: "Ad",
                table: "Hesaplar",
                newName: "SahipAdi");

            migrationBuilder.AddColumn<decimal>(
                name: "GuncelFiyat",
                table: "Varliklar",
                type: "TEXT",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);
        }
    }
}
