using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

public class DovizFiyatSaglayiciTestleri
{
    private static readonly DateTimeOffset Cumartesi = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);

    private static Varlik UsdTry() => new("USDTRY", "ABD Doları / Türk Lirası", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY);

    private static FrankfurterKurServisi Kurlar(SahteHttpIsleyici isleyici, TimeProvider? zaman = null) =>
        new(new HttpClient(isleyici), zaman: zaman ?? new SabitZaman(Cumartesi));

    [Fact]
    public async Task IlkFiyat_GunlukReferansKurudur_GunIciHareketBununEtrafindaOlur()
    {
        var piyasa = new SimuleFiyatSaglayici(seed: 3, oynaklik: 0.01m);   // örnek başlangıç USDTRY = 41
        var doviz = new DovizFiyatSaglayici(Kurlar(SahteHttpIsleyici.BasariliFrankfurter()), piyasa);
        var usdTry = UsdTry();

        Assert.Equal(50.63215m, await doviz.GuncelFiyatAlAsync(usdTry));   // gerçek günlük kur

        for (int i = 0; i < 10; i++)
            piyasa.AdimIlerle();
        decimal gunIci = await doviz.GuncelFiyatAlAsync(usdTry);

        Assert.NotEqual(50.63215m, gunIci);                                // simülasyon hareket ettirdi
        Assert.InRange(gunIci, 50.63215m * 0.85m, 50.63215m * 1.15m);      // ama günlük kurun etrafında (10 adım × en fazla %1)
    }

    [Fact]
    public async Task YeniGununKuruGelince_SimulasyonYenidenSabitlenir()
    {
        var zaman = new SabitZaman(Cumartesi);
        var piyasa = new SimuleFiyatSaglayici(seed: 3);
        var isleyici = new SahteHttpIsleyici((istek, _) =>
        {
            // Pazartesi (30 Kasım) yeni kur yayınlanmış olsun.
            bool pazartesi = zaman.GetUtcNow().Day == 30;
            string birim = istek.RequestUri!.Segments[^2].TrimEnd('/').ToUpperInvariant();
            string kur = birim == "USD" ? (pazartesi ? "51" : "50") : "1";
            string tarih = pazartesi ? "2026-11-30" : "2026-11-27";
            return Task.FromResult(SahteHttpIsleyici.Json($$"""{"date":"{{tarih}}","base":"{{birim}}","quote":"TRY","rate":{{kur}}}"""));
        });
        var doviz = new DovizFiyatSaglayici(Kurlar(isleyici, zaman), piyasa);

        Assert.Equal(50m, await doviz.GuncelFiyatAlAsync(UsdTry()));
        piyasa.AdimIlerle();

        zaman.Simdi = new DateTimeOffset(2026, 11, 30, 14, 0, 0, TimeSpan.Zero);
        Assert.Equal(51m, await doviz.GuncelFiyatAlAsync(UsdTry()));
    }

    [Fact]
    public async Task DovizOlmayanVarlik_FiyatAlinamadi()
    {
        var doviz = new DovizFiyatSaglayici(Kurlar(SahteHttpIsleyici.BasariliFrankfurter()), new SimuleFiyatSaglayici(seed: 1));

        await Assert.ThrowsAsync<FiyatAlinamadiException>(() => doviz.GuncelFiyatAlAsync(Ornek.Aapl()));
    }

    [Fact]
    public async Task KurAlinamazsa_KurBulunamadi()
    {
        var hataVeren = new SahteHttpIsleyici((_, _) => throw new HttpRequestException("ağ yok"));
        var doviz = new DovizFiyatSaglayici(Kurlar(hataVeren), new SimuleFiyatSaglayici(seed: 1));

        await Assert.ThrowsAsync<KurBulunamadiException>(() => doviz.GuncelFiyatAlAsync(UsdTry()));
    }
}

public class BilesikDovizTestleri
{
    private static readonly DateTimeOffset Cumartesi = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);
    private static Varlik UsdTry() => new("USDTRY", "ABD Doları / Türk Lirası", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY);

    private static (BilesikFiyatSaglayici Bilesik, SimuleFiyatSaglayici Piyasa) Kur(SahteHttpIsleyici isleyici)
    {
        var piyasa = new SimuleFiyatSaglayici(seed: 1);   // örnek başlangıç USDTRY = 41, AAPL = 230
        var kurlar = new FrankfurterKurServisi(new HttpClient(isleyici), zaman: new SabitZaman(Cumartesi));
        var bilesik = new BilesikFiyatSaglayici(piyasa);
        bilesik.SaglayiciKaydet(Piyasa.Doviz, new DovizFiyatSaglayici(kurlar, piyasa));
        return (bilesik, piyasa);
    }

    [Fact]
    public async Task Doviz_FrankfurterdenGelir_AbdHissesiSimulasyondanGelir_KaynakGunlugeYazilir()
    {
        var (bilesik, _) = Kur(SahteHttpIsleyici.BasariliFrankfurter());

        Assert.Equal(50.63215m, await bilesik.GuncelFiyatAlAsync(UsdTry()));
        Assert.Equal(230m, await bilesik.GuncelFiyatAlAsync(Ornek.Aapl()));

        Assert.StartsWith(FrankfurterKurServisi.KaynakAdi, bilesik.KullanilanKaynaklar["USDTRY"]);
        Assert.Equal("Simülasyon", bilesik.KullanilanKaynaklar["AAPL"]);
        Assert.Equal(2, bilesik.Gunluk.Count);
        Assert.Empty(bilesik.Uyarilar);

        await bilesik.GuncelFiyatAlAsync(UsdTry());   // aynı kaynak: günlük büyümez
        Assert.Equal(2, bilesik.Gunluk.Count);
    }

    [Fact]
    public async Task FrankfurterHataVerirse_DovizSimulasyonaDuser_VeUyariYazilir()
    {
        var hataVeren = new SahteHttpIsleyici((_, _) =>
            Task.FromResult(SahteHttpIsleyici.Json("hata", System.Net.HttpStatusCode.InternalServerError)));
        var (bilesik, _) = Kur(hataVeren);

        decimal fiyat = await bilesik.GuncelFiyatAlAsync(UsdTry());

        Assert.Equal(41m, fiyat);   // simülasyonun örnek başlangıç değeri
        Assert.Equal("Simülasyon", bilesik.KullanilanKaynaklar["USDTRY"]);
        var uyari = Assert.Single(bilesik.Uyarilar);
        Assert.Contains("500", uyari);
    }
}
