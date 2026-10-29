using PortfolioSim.Business.Motor;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Tests;

/// <summary>Emir gerçekleşmesinin veritabanına tek parça yazıldığını doğrular.</summary>
public class EmirKayitTestleri
{
    /// <summary>100.000 TL'lik hesap, AAPL varlığı ve 10 adet 200 USD limit alış emri hazırlar.</summary>
    private static (int HesapId, int EmirId) Hazirla(BellekVeriTabani vt)
    {
        using var baglam = vt.YeniBaglam();
        var s = new TestServisleri(baglam);
        var aapl = s.Varliklar.Ekle(Ornek.Aapl());
        var hesap = s.Hesaplar.Olustur("Ali");
        s.Hesaplar.ParaYatir(hesap.Id, 100_000m);
        var emir = s.Emirler.EmirVer(new LimitEmri(hesap, aapl, EmirYonu.Al, 10, 200m));
        return (hesap.Id, emir.Id);
    }

    private static EmirMotoru FiyatliMotor(decimal aaplFiyati)
    {
        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("AAPL", aaplFiyati);
        return new EmirMotoru(fiyatlar, Ornek.Kur(usdTry: 40m));
    }

    [Fact]
    public async Task EmirGerceklesince_EmirBakiyePozisyonVeIslemKaydedilir()
    {
        using var vt = new BellekVeriTabani();
        var (hesapId, emirId) = Hazirla(vt);

        using (var baglam = vt.YeniBaglam())
        {
            var sonuc = Assert.Single(await new TestServisleri(baglam, FiyatliMotor(190m)).Emirler.BekleyenleriIsleAsync());
            Assert.Equal(IsleyisDurumu.Gerceklesti, sonuc.Durum);
        }

        using (var baglam = vt.YeniBaglam())   // yeniden açıp kontrol
        {
            var s = new TestServisleri(baglam);
            var hesap = s.Hesaplar.Getir(hesapId);
            Assert.Equal(100_000m - 76_000m, hesap.Bakiye);   // 10 × 190 USD × 40 TL
            var pozisyon = Assert.Single(hesap.Pozisyonlar);
            Assert.Equal("AAPL", pozisyon.Varlik.Sembol);
            Assert.Equal(10m, pozisyon.Adet);
            Assert.Equal(EmirDurumu.Gerceklesti, s.Emirler.Getir(emirId).Durum);
            var islem = Assert.Single(s.Islemler.HesabinIslemleri(hesapId));
            Assert.Equal(76_000m, islem.Tutar);
            Assert.Equal(emirId, islem.EmirId);
        }
    }

    [Fact]
    public async Task KosulSaglanmazsa_HicbirSeyDegismez()
    {
        using var vt = new BellekVeriTabani();
        var (hesapId, emirId) = Hazirla(vt);

        using (var baglam = vt.YeniBaglam())
        {
            var sonuc = Assert.Single(await new TestServisleri(baglam, FiyatliMotor(210m)).Emirler.BekleyenleriIsleAsync());
            Assert.Equal(IsleyisDurumu.Bekliyor, sonuc.Durum);
        }

        using (var baglam = vt.YeniBaglam())
        {
            var s = new TestServisleri(baglam);
            Assert.Equal(100_000m, s.Hesaplar.Getir(hesapId).Bakiye);
            Assert.Equal(EmirDurumu.Bekliyor, s.Emirler.Getir(emirId).Durum);
        }
    }

    [Fact]
    public async Task YetersizBakiyeliEmir_IptalDurumuKaydedilir()
    {
        using var vt = new BellekVeriTabani();
        int emirId;
        using (var baglam = vt.YeniBaglam())
        {
            var s = new TestServisleri(baglam);
            var aapl = s.Varliklar.Ekle(Ornek.Aapl());
            var hesap = s.Hesaplar.Olustur("Az Paralı");
            s.Hesaplar.ParaYatir(hesap.Id, 1_000m);
            emirId = s.Emirler.EmirVer(new PiyasaEmri(hesap, aapl, EmirYonu.Al, 10)).Id;
        }

        using (var baglam = vt.YeniBaglam())
        {
            var sonuc = Assert.Single(await new TestServisleri(baglam, FiyatliMotor(190m)).Emirler.BekleyenleriIsleAsync());
            Assert.Equal(IsleyisDurumu.IptalEdildi, sonuc.Durum);
        }

        using (var baglam = vt.YeniBaglam())
            Assert.Equal(EmirDurumu.IptalEdildi, new TestServisleri(baglam).Emirler.Getir(emirId).Durum);
    }

    [Fact]
    public async Task KayitSirasindaHataOlursa_HicbirDegisiklikYazilmaz()
    {
        using var vt = new BellekVeriTabani();
        var (hesapId, emirId) = Hazirla(vt);

        // Bu bağlamda her SaveChanges hata verir: emir bellekte gerçekleşir ama kaydedilemez.
        using (var baglam = vt.YakalayiciliBaglam(new HataVerenKayitYakalayici()))
        {
            var sonuc = Assert.Single(await new TestServisleri(baglam, FiyatliMotor(190m)).Emirler.BekleyenleriIsleAsync());
            Assert.Equal(IsleyisDurumu.Islenemedi, sonuc.Durum);
            Assert.Null(sonuc.Islem);
        }

        // Veritabanı hiç değişmemiş olmalı: yarım kalmış durum yok.
        using (var baglam = vt.YeniBaglam())
        {
            var s = new TestServisleri(baglam);
            var hesap = s.Hesaplar.Getir(hesapId);
            Assert.Equal(100_000m, hesap.Bakiye);
            Assert.Empty(hesap.Pozisyonlar);
            Assert.Equal(EmirDurumu.Bekliyor, s.Emirler.Getir(emirId).Durum);
            Assert.Empty(s.Islemler.HesabinIslemleri(hesapId));
        }
    }
}
