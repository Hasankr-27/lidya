using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioSim.Data.Migrations
{
    /// <inheritdoc />
    public partial class KurOnbellegi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Kurlar",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ParaBirimi = table.Column<string>(type: "TEXT", nullable: false),
                    TlKarsiligi = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    KurTarihi = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    CekilmeZamani = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Kaynak = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Kurlar", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Kurlar_ParaBirimi",
                table: "Kurlar",
                column: "ParaBirimi",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Kurlar");
        }
    }
}
