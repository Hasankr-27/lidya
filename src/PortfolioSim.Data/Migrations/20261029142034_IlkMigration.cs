using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioSim.Data.Migrations
{
    /// <inheritdoc />
    public partial class IlkMigration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Hesaplar",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SahipAdi = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Bakiye = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Hesaplar", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Varliklar",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Sembol = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Ad = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Tur = table.Column<string>(type: "TEXT", nullable: false),
                    GuncelFiyat = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Varliklar", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Emirler",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    HesapId = table.Column<int>(type: "INTEGER", nullable: false),
                    VarlikId = table.Column<int>(type: "INTEGER", nullable: false),
                    Yon = table.Column<string>(type: "TEXT", nullable: false),
                    Adet = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    Durum = table.Column<string>(type: "TEXT", nullable: false),
                    OlusturmaZamani = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EmirTuru = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                    LimitFiyati = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: true),
                    StopFiyati = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Emirler", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Emirler_Hesaplar_HesapId",
                        column: x => x.HesapId,
                        principalTable: "Hesaplar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Emirler_Varliklar_VarlikId",
                        column: x => x.VarlikId,
                        principalTable: "Varliklar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Islemler",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EmirId = table.Column<int>(type: "INTEGER", nullable: false),
                    HesapId = table.Column<int>(type: "INTEGER", nullable: false),
                    VarlikId = table.Column<int>(type: "INTEGER", nullable: false),
                    Yon = table.Column<string>(type: "TEXT", nullable: false),
                    Adet = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    Fiyat = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    Zaman = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Islemler", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Islemler_Hesaplar_HesapId",
                        column: x => x.HesapId,
                        principalTable: "Hesaplar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Islemler_Varliklar_VarlikId",
                        column: x => x.VarlikId,
                        principalTable: "Varliklar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Pozisyonlar",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    HesapId = table.Column<int>(type: "INTEGER", nullable: false),
                    VarlikId = table.Column<int>(type: "INTEGER", nullable: false),
                    Adet = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    OrtalamaMaliyet = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pozisyonlar", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Pozisyonlar_Hesaplar_HesapId",
                        column: x => x.HesapId,
                        principalTable: "Hesaplar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Pozisyonlar_Varliklar_VarlikId",
                        column: x => x.VarlikId,
                        principalTable: "Varliklar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Emirler_HesapId",
                table: "Emirler",
                column: "HesapId");

            migrationBuilder.CreateIndex(
                name: "IX_Emirler_VarlikId",
                table: "Emirler",
                column: "VarlikId");

            migrationBuilder.CreateIndex(
                name: "IX_Islemler_HesapId",
                table: "Islemler",
                column: "HesapId");

            migrationBuilder.CreateIndex(
                name: "IX_Islemler_VarlikId",
                table: "Islemler",
                column: "VarlikId");

            migrationBuilder.CreateIndex(
                name: "IX_Pozisyonlar_HesapId_VarlikId",
                table: "Pozisyonlar",
                columns: new[] { "HesapId", "VarlikId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pozisyonlar_VarlikId",
                table: "Pozisyonlar",
                column: "VarlikId");

            migrationBuilder.CreateIndex(
                name: "IX_Varliklar_Sembol",
                table: "Varliklar",
                column: "Sembol",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Emirler");

            migrationBuilder.DropTable(
                name: "Islemler");

            migrationBuilder.DropTable(
                name: "Pozisyonlar");

            migrationBuilder.DropTable(
                name: "Hesaplar");

            migrationBuilder.DropTable(
                name: "Varliklar");
        }
    }
}
