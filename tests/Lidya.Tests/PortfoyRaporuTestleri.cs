using Lidya.Business.Portfoy;
using Lidya.Business.Rapor;
using Lidya.Domain.Enums;
using Lidya.Domain.Modeller;

namespace Lidya.Tests;

public class PortfoyRaporuTestleri
{
    /// <summary>Yerel saat dilimi UTC olan sabit saat: test, makinenin saat diliminden bağımsız olur.</summary>
    private sealed class UtcSabitZaman(DateTimeOffset simdi) : SabitZaman(simdi)
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static readonly DateTimeOffset RaporAni = new(2026, 12, 23, 14, 5, 0, TimeSpan.Zero);

    private static PortfoyRaporuHazirlayici Hazirlayici(SahteFiyatSaglayici fiyatlar, decimal usdTry = 42m) =>
        new(new PortfoyHesaplayici(fiyatlar, Ornek.Kur(usdTry)), new UtcSabitZaman(RaporAni));

    [Fact]
    public async Task Rapor_BaslikAdTarihNakitVeNotuIcerir()
    {
        var hesap = new Hesap("Kış Dönemi");
        hesap.ParaYatir(1_234.5m);

        var rapor = await Hazirlayici(new SahteFiyatSaglayici()).HazirlaAsync(hesap, "BIST: Simülasyon");

        Assert.Equal("Lidya — Portföy Raporu", rapor.Baslik);
        Assert.Equal("Kış Dönemi", rapor.SimulasyonAdi);
        Assert.Equal("23.12.2026 14:05", rapor.OlusturmaZamani);
        Assert.Equal("1.234,50 TRY", rapor.NakitBakiye);
        Assert.Equal("1.234,50 TRY", rapor.ToplamPortfoyDegeri);
        Assert.Equal("0,00 TRY", rapor.ToplamKarZarar);
        Assert.Empty(rapor.Satirlar);
        Assert.Equal("Veri kaynağı: BIST: Simülasyon", rapor.VeriKaynagi);
        Assert.Equal("Eğitim amaçlı simülasyondur, yatırım tavsiyesi değildir.", rapor.Uyari);
    }

    [Fact]
    public async Task Rapor_PozisyonSatirlariniHesapParaBirimindeVeTurkceBicimdeVerir()
    {
        // 10 AAPL 76.000 TL'ye alınmış; şimdi 200 USD × 42 TL = 84.000 TL → +8.000 TL (%10,53).
        var hesap = Ornek.TryHesap(110_000m);   // iki alıştan sonra 4.000 TL nakit kalır
        hesap.AlisUygula(Ornek.Aapl(), 10, 76_000m);
        // 100 THYAO 30.000 TL'ye alınmış; şimdi 280 TL → 28.000 TL → -2.000 TL (%-6,67).
        hesap.AlisUygula(Ornek.Thyao(), 100, 30_000m);

        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("AAPL", 200m);
        fiyatlar.FiyatBelirle("THYAO", 280m);

        var rapor = await Hazirlayici(fiyatlar).HazirlaAsync(hesap, "ABD: Finnhub");

        Assert.Equal(7, rapor.KolonBasliklari.Count);
        Assert.Contains("Güncel değer (TRY)", rapor.KolonBasliklari);
        Assert.Equal(["AAPL", "THYAO"], rapor.Satirlar.Select(s => s.Sembol));

        var aapl = rapor.Satirlar[0];
        Assert.Equal("10", aapl.Adet);
        Assert.Equal("7.600,00", aapl.OrtalamaMaliyet);
        Assert.Equal("200,00 USD", aapl.GuncelFiyat);
        Assert.Equal("84.000,00", aapl.GuncelDeger);
        Assert.Equal("+8.000,00", aapl.KarZarar);
        Assert.Equal("%+10,53", aapl.KarZararYuzdesi);
        Assert.Equal(8_000m, aapl.KarZararDegeri);

        var thyao = rapor.Satirlar[1];
        Assert.Equal("280,00 TRY", thyao.GuncelFiyat);
        Assert.Equal("-2.000,00", thyao.KarZarar);
        Assert.Equal("%-6,67", thyao.KarZararYuzdesi);

        Assert.Equal("4.000,00 TRY", rapor.NakitBakiye);
        Assert.Equal("116.000,00 TRY", rapor.ToplamPortfoyDegeri);   // 4.000 nakit + 84.000 + 28.000
        Assert.Equal("+6.000,00 TRY", rapor.ToplamKarZarar);
        Assert.Equal(6_000m, rapor.ToplamKarZararDegeri);
    }

    [Fact]
    public async Task Rapor_KaynakBossaTireYazar()
    {
        var rapor = await Hazirlayici(new SahteFiyatSaglayici()).HazirlaAsync(Ornek.TryHesap(0m), "  ");
        Assert.Equal("Veri kaynağı: —", rapor.VeriKaynagi);
    }

    [Fact]
    public async Task Rapor_HesapNullIseHataVerir()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => Hazirlayici(new SahteFiyatSaglayici()).HazirlaAsync(null!, "x"));
    }
}
