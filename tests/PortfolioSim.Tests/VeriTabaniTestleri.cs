using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PortfolioSim.Business.Motor;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>Gerçek dosya yerine bellekteki SQLite ile eşlemeyi doğrular.</summary>
public class VeriTabaniTestleri
{
    private static DbContextOptions<PortfolioSimContext> BellekAyarlari(SqliteConnection baglanti) =>
        new DbContextOptionsBuilder<PortfolioSimContext>().UseSqlite(baglanti).Options;

    [Fact]
    public void LimitEmri_KaydedilipOkununca_TuruVeLimitFiyatiKorunur()
    {
        using var baglanti = new SqliteConnection("DataSource=:memory:");
        baglanti.Open();   // bellek veritabanı bağlantı kapanınca silinir, o yüzden açık tutuyoruz
        var ayarlar = BellekAyarlari(baglanti);

        using (var baglam = new PortfolioSimContext(ayarlar))
        {
            baglam.Database.EnsureCreated();
            var hesap = new Hesap("Ali", 10_000m);
            var varlik = new Varlik("THYAO", "Türk Hava Yolları", VarlikTuru.Hisse, 200m);
            baglam.Emirler.Add(new LimitEmri(hesap, varlik, EmirYonu.Alis, 10, 185m));
            baglam.SaveChanges();
        }

        using (var baglam = new PortfolioSimContext(ayarlar))
        {
            var emir = Assert.IsType<LimitEmri>(baglam.Emirler.Single());
            Assert.Equal(185m, emir.LimitFiyati);
            Assert.Equal(EmirDurumu.Bekliyor, emir.Durum);
        }
    }

    [Fact]
    public void EmirGerceklesince_PozisyonVeBakiyeVeritabaninaYazilir()
    {
        using var baglanti = new SqliteConnection("DataSource=:memory:");
        baglanti.Open();
        var ayarlar = BellekAyarlari(baglanti);

        using (var baglam = new PortfolioSimContext(ayarlar))
        {
            baglam.Database.EnsureCreated();
            var hesap = new Hesap("Ali", 10_000m);
            var varlik = new Varlik("THYAO", "Türk Hava Yolları", VarlikTuru.Hisse, 200m);
            var emir = new PiyasaEmri(hesap, varlik, EmirYonu.Alis, 5);
            baglam.Emirler.Add(emir);
            baglam.SaveChanges();

            var motor = new EmirMotoru();
            motor.EmirEkle(emir);
            var islemler = motor.FiyatIleIsle(varlik, 200m);
            baglam.Islemler.AddRange(islemler);
            baglam.SaveChanges();
        }

        using (var baglam = new PortfolioSimContext(ayarlar))
        {
            var hesap = baglam.Hesaplar.Include(h => h.Pozisyonlar).Single();
            Assert.Equal(9_000m, hesap.Bakiye);
            Assert.Equal(5m, Assert.Single(hesap.Pozisyonlar).Adet);
            Assert.Equal(EmirDurumu.Gerceklesti, baglam.Emirler.Single().Durum);
            Assert.Single(baglam.Islemler);
        }
    }
}
