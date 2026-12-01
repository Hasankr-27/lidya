using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioSim.Data.Migrations
{
    /// <inheritdoc />
    public partial class HesapTarihleri : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "OlusturmaZamani",
                table: "Hesaplar",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<DateTime>(
                name: "SonKullanimZamani",
                table: "Hesaplar",
                type: "TEXT",
                nullable: true);

            // Bu sütundan önce açılmış hesaplar: oluşturma zamanı olarak ilk emirlerinin zamanı, emir yoksa
            // migration'ın çalıştığı an yazılır (0001-01-01 gibi anlamsız bir tarih görünmesin). SQLite saati UTC verir.
            migrationBuilder.Sql(
                """
                UPDATE Hesaplar
                SET OlusturmaZamani = COALESCE(
                    (SELECT MIN(e.OlusturmaZamani) FROM Emirler e WHERE e.HesapId = Hesaplar.Id),
                    strftime('%Y-%m-%d %H:%M:%S', 'now'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OlusturmaZamani",
                table: "Hesaplar");

            migrationBuilder.DropColumn(
                name: "SonKullanimZamani",
                table: "Hesaplar");
        }
    }
}
