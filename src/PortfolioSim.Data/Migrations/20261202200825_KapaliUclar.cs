using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioSim.Data.Migrations
{
    /// <inheritdoc />
    public partial class KapaliUclar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "KapaliUclar",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Saglayici = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Uc = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    AnahtarIzi = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false),
                    HttpKodu = table.Column<int>(type: "INTEGER", nullable: false),
                    DogrulamaZamani = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KapaliUclar", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_KapaliUclar_Saglayici_Uc",
                table: "KapaliUclar",
                columns: new[] { "Saglayici", "Uc" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KapaliUclar");
        }
    }
}
