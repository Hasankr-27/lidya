using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Motor;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Tests;

/// <summary>Gerçek dosya yerine bellekteki SQLite ile EF eşlemesini doğrular.</summary>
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
            baglam.Emirler.Add(new LimitEmri(Ornek.TryHesap(10_000m), Ornek.Aapl(), EmirYonu.Al, 10, 185m));
            baglam.SaveChanges();
        }

        using (var baglam = new PortfolioSimContext(ayarlar))
        {
            var emir = Assert.IsType<LimitEmri>(baglam.Emirler.Include(e => e.Varlik).Single());
            Assert.Equal(185m, emir.LimitFiyati);
            Assert.Equal(EmirDurumu.Bekliyor, emir.Durum);
            Assert.Equal(ParaBirimi.USD, emir.Varlik.ParaBirimi);
            Assert.Equal(Piyasa.ABD, emir.Varlik.Piyasa);
        }
    }

    [Fact]
    public void EmirGerceklesince_PozisyonBakiyeVeIslemVeritabaninaYazilir()
    {
        using var baglanti = new SqliteConnection("DataSource=:memory:");
        baglanti.Open();
        var ayarlar = BellekAyarlari(baglanti);

        using (var baglam = new PortfolioSimContext(ayarlar))
        {
            baglam.Database.EnsureCreated();
            var hesap = Ornek.TryHesap(10_000m);
            var emir = new PiyasaEmri(hesap, Ornek.Thyao(), EmirYonu.Al, 5);
            baglam.Emirler.Add(emir);
            baglam.SaveChanges();

            var motor = new EmirMotoru(new SimuleFiyatSaglayici(seed: 1), Ornek.Kur());
            motor.EmirEkle(emir);
            var sonuc = Assert.Single(motor.FiyatIleIsle(emir.Varlik, 200m));
            baglam.Islemler.Add(sonuc.Islem!);
            baglam.SaveChanges();
        }

        using (var baglam = new PortfolioSimContext(ayarlar))
        {
            var hesap = baglam.Hesaplar.Include(h => h.Pozisyonlar).Single();
            Assert.Equal(9_000m, hesap.Bakiye);
            Assert.Equal(ParaBirimi.TRY, hesap.ParaBirimi);
            Assert.Equal(5m, Assert.Single(hesap.Pozisyonlar).Adet);
            Assert.Equal(EmirDurumu.Gerceklesti, baglam.Emirler.Single().Durum);
            Assert.Equal(1_000m, baglam.Islemler.Single().Tutar);
        }
    }

    [Fact]
    public void ZamanDamgalari_UtcOlusturulurVeVeritabanindanUtcOkunur()
    {
        using var baglanti = new SqliteConnection("DataSource=:memory:");
        baglanti.Open();
        var ayarlar = BellekAyarlari(baglanti);
        var once = DateTime.UtcNow;

        using (var baglam = new PortfolioSimContext(ayarlar))
        {
            baglam.Database.EnsureCreated();
            var emir = new PiyasaEmri(Ornek.TryHesap(10_000m), Ornek.Thyao(), EmirYonu.Al, 1);
            Assert.Equal(DateTimeKind.Utc, emir.OlusturmaZamani.Kind);
            baglam.Emirler.Add(emir);
            baglam.SaveChanges();
        }

        using (var baglam = new PortfolioSimContext(ayarlar))
        {
            var zaman = baglam.Emirler.Single().OlusturmaZamani;
            Assert.Equal(DateTimeKind.Utc, zaman.Kind);
            Assert.True(zaman >= once.AddSeconds(-1) && zaman <= DateTime.UtcNow.AddSeconds(1));
        }
    }
}
