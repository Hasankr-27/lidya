using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Tests;

public class FiyatVePortfoyTestleri
{
    [Fact]
    public async Task PortfoyHesaplayici_KarZarariHesapParaBirimindeHesaplar()
    {
        // 10 AAPL, toplam 76.000 TL maliyetle alınmış (190 USD × 40 TL).
        var hesap = Ornek.TryHesap(100_000m);
        var aapl = Ornek.Aapl();
        hesap.AlisUygula(aapl, 10, 76_000m);

        // Şimdi fiyat 200 USD, kur 42 TL: değer = 10 × 200 × 42 = 84.000 TL
        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("AAPL", 200m);
        var hesaplayici = new PortfoyHesaplayici(fiyatlar, Ornek.Kur(usdTry: 42m));

        var ozet = await hesaplayici.HesaplaAsync(hesap);

        var pozisyon = Assert.Single(ozet.Pozisyonlar);
        Assert.Equal(84_000m, pozisyon.GuncelDeger);
        Assert.Equal(76_000m, pozisyon.Maliyet);
        Assert.Equal(8_000m, pozisyon.KarZarar);
        Assert.Equal(10.53m, pozisyon.KarZararYuzdesi);   // 8.000 / 76.000 = %10,526...
        Assert.Equal(24_000m, ozet.Nakit);
        Assert.Equal(108_000m, ozet.ToplamDeger);
        Assert.Equal(ParaBirimi.TRY, ozet.ParaBirimi);
    }

    [Fact]
    public void SabitKurServisi_IkiYabanciParaArasindaTlUzerindenCevirir()
    {
        var kur = new SabitKurServisi(new Dictionary<ParaBirimi, decimal>
        {
            [ParaBirimi.USD] = 40m,
            [ParaBirimi.EUR] = 50m,
        });

        Assert.Equal(400m, kur.Cevir(10m, ParaBirimi.USD, ParaBirimi.TRY));
        Assert.Equal(8m, kur.Cevir(10m, ParaBirimi.USD, ParaBirimi.EUR));   // 400 TL / 50
        Assert.Equal(10m, kur.Cevir(10m, ParaBirimi.TRY, ParaBirimi.TRY));
        Assert.Throws<KurBulunamadiException>(() => kur.Cevir(1m, ParaBirimi.JPY, ParaBirimi.TRY));
    }

    [Fact]
    public async Task SimuleFiyatSaglayici_AyniSeedAyniFiyatDizisiniUretir()
    {
        var a = new SimuleFiyatSaglayici(seed: 42);
        var b = new SimuleFiyatSaglayici(seed: 42);
        var aapl = Ornek.Aapl();

        for (int i = 0; i < 20; i++)
        {
            a.AdimIlerle();
            b.AdimIlerle();
            Assert.Equal(await a.GuncelFiyatAlAsync(aapl), await b.GuncelFiyatAlAsync(aapl));
        }
    }

    [Fact]
    public async Task BilesikFiyatSaglayici_SaglayiciHataVerinceSimulasyonaDuser()
    {
        var yedek = new SahteFiyatSaglayici();
        yedek.FiyatBelirle("AAPL", 123m);
        var bilesik = new BilesikFiyatSaglayici(yedek);
        bilesik.SaglayiciKaydet(Piyasa.ABD, new HataliFiyatSaglayici());

        decimal fiyat = await bilesik.GuncelFiyatAlAsync(Ornek.Aapl());

        Assert.Equal(123m, fiyat);
        Assert.Single(bilesik.Uyarilar);
    }

    [Fact]
    public void SimuleKurServisi_KuruPiyasadakiDovizCiftindenOkur()
    {
        var piyasa = new SimuleFiyatSaglayici(seed: 1);   // örnek başlangıç: USDTRY = 41
        var kur = new SimuleKurServisi(piyasa);

        Assert.Equal(410m, kur.Cevir(10m, ParaBirimi.USD, ParaBirimi.TRY));
    }
}
