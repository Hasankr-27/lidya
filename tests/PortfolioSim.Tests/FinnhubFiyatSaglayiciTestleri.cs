using System.Net;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>Finnhub sağlayıcısını sahte HTTP yanıtlarıyla test eder; gerçek Finnhub'a istek atılmaz.</summary>
public class FinnhubFiyatSaglayiciTestleri
{
    private const string TestAnahtari = "test-anahtari-gercek-degil";
    private static readonly DateTimeOffset Simdi = new(2026, 11, 27, 16, 0, 0, TimeSpan.Zero);

    private static Varlik Msft() => new("MSFT", "Microsoft", VarlikTuru.Hisse, Piyasa.ABD, ParaBirimi.USD);

    /// <summary>Finnhub /quote yanıtı; sembole göre fiyat verir.</summary>
    public static SahteHttpIsleyici BasariliFinnhub(decimal aapl = 261.74m, long zaman = 1764277200) => new((istek, _) =>
    {
        decimal fiyat = istek.RequestUri!.Query.Contains("AAPL") ? aapl : 500m;
        string c = fiyat.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Task.FromResult(SahteHttpIsleyici.Json(
            $$"""{"c":{{c}},"d":0.5,"dp":0.19,"h":263.31,"l":260.68,"o":261.07,"pc":261.24,"t":{{zaman}}}"""));
    });

    private static FinnhubFiyatSaglayici Saglayici(SahteHttpIsleyici isleyici, SimuleFiyatSaglayici? piyasa = null,
        string? anahtar = TestAnahtari, TimeProvider? zaman = null, int hizSiniri = 50, TimeSpan? zamanAsimi = null) =>
        new(new HttpClient(isleyici), piyasa ?? new SimuleFiyatSaglayici(seed: 1), anahtar,
            zaman ?? new SabitZaman(Simdi), zamanAsimi, hizSiniri);

    [Fact]
    public async Task BasariliYanit_FiyatReferansOlur_AnahtarBasliktaGider()
    {
        HttpRequestMessage? sonIstek = null;
        var yakalayan = new SahteHttpIsleyici(async (istek, iptal) =>
        {
            sonIstek = istek;
            return await BasariliFinnhub().GonderAsync(istek, iptal);
        });
        var finnhub = Saglayici(yakalayan);

        Assert.Equal(261.74m, await finnhub.GuncelFiyatAlAsync(Ornek.Aapl()));

        var adres = Assert.Single(yakalayan.Istekler);
        Assert.Equal("https://finnhub.io/api/v1/quote?symbol=AAPL", adres.AbsoluteUri);
        Assert.DoesNotContain(TestAnahtari, adres.AbsoluteUri);   // anahtar URL'de değil
        Assert.Equal(TestAnahtari, sonIstek!.Headers.GetValues("X-Finnhub-Token").Single());
        Assert.Equal("Finnhub + simüle gün içi hareket", finnhub.KaynakAdi);
    }

    [Fact]
    public async Task GunIciHareket_ReferansEtrafindaSimuleEdilir_BorsaKapaliykenYenidenSabitlenmez()
    {
        var zaman = new SabitZaman(Simdi);
        var piyasa = new SimuleFiyatSaglayici(seed: 3, oynaklik: 0.01m);   // örnek başlangıç AAPL = 230
        var isleyici = BasariliFinnhub();
        var finnhub = Saglayici(isleyici, piyasa, zaman: zaman);

        Assert.Equal(261.74m, await finnhub.GuncelFiyatAlAsync(Ornek.Aapl()));
        for (int i = 0; i < 10; i++)
            piyasa.AdimIlerle();

        // 30 sn sonra tekrar soruldu, borsa kapalı: Finnhub aynı fiyat ve zamanı verdi → simülasyon sıfırlanmaz.
        zaman.Simdi = Simdi.AddSeconds(31);
        decimal gunIci = await finnhub.GuncelFiyatAlAsync(Ornek.Aapl());

        Assert.Equal(2, isleyici.Istekler.Count);
        Assert.NotEqual(261.74m, gunIci);
        Assert.InRange(gunIci, 261.74m * 0.85m, 261.74m * 1.15m);
    }

    [Fact]
    public async Task YeniGercekFiyatGelince_SimulasyonOnaSabitlenir()
    {
        var zaman = new SabitZaman(Simdi);
        var piyasa = new SimuleFiyatSaglayici(seed: 3);
        decimal gercek = 261.74m;
        long t = 1764277200;
        var isleyici = new SahteHttpIsleyici((istek, iptal) => BasariliFinnhub(gercek, t).GonderAsync(istek, iptal));
        var finnhub = Saglayici(isleyici, piyasa, zaman: zaman);

        await finnhub.GuncelFiyatAlAsync(Ornek.Aapl());
        piyasa.AdimIlerle();

        gercek = 263m;
        t += 60;
        zaman.Simdi = Simdi.AddSeconds(31);
        Assert.Equal(263m, await finnhub.GuncelFiyatAlAsync(Ornek.Aapl()));
    }

    [Fact]
    public async Task OtuzSaniyeIcinde_IstekAtilmaz()
    {
        var zaman = new SabitZaman(Simdi);
        var isleyici = BasariliFinnhub();
        var finnhub = Saglayici(isleyici, zaman: zaman);

        await finnhub.GuncelFiyatAlAsync(Ornek.Aapl());
        zaman.Simdi = Simdi.AddSeconds(29);
        await finnhub.GuncelFiyatAlAsync(Ornek.Aapl());
        await finnhub.GuncelFiyatAlAsync(Ornek.Aapl());

        Assert.Single(isleyici.Istekler);
    }

    [Fact]
    public async Task Http429_HizSiniriAsildiException_VeBirDakikaIstekAtilmaz()
    {
        var zaman = new SabitZaman(Simdi);
        var isleyici = new SahteHttpIsleyici((_, _) =>
            Task.FromResult(SahteHttpIsleyici.Json("""{"error":"API limit reached"}""", HttpStatusCode.TooManyRequests)));
        var finnhub = Saglayici(isleyici, zaman: zaman);

        var hata = await Assert.ThrowsAsync<HizSiniriAsildiException>(() => finnhub.GuncelFiyatAlAsync(Ornek.Aapl()));
        Assert.Contains("429", hata.Message);

        // Başka bir sembol de bekler: sunucuya tekrar gidilmez.
        zaman.Simdi = Simdi.AddSeconds(10);
        await Assert.ThrowsAsync<HizSiniriAsildiException>(() => finnhub.GuncelFiyatAlAsync(Msft()));
        Assert.Single(isleyici.Istekler);
    }

    [Fact]
    public async Task KendiHizSinirlayicimiz_SinirDolunca_IstekAtmaz()
    {
        var zaman = new SabitZaman(Simdi);
        var isleyici = BasariliFinnhub();
        var finnhub = Saglayici(isleyici, zaman: zaman, hizSiniri: 1);

        await finnhub.GuncelFiyatAlAsync(Ornek.Aapl());
        await Assert.ThrowsAsync<HizSiniriAsildiException>(() => finnhub.GuncelFiyatAlAsync(Msft()));
        Assert.Single(isleyici.Istekler);

        // Önbelleği eskimiş sembol: sınır doluyken eski referans fiyat kullanılır.
        zaman.Simdi = Simdi.AddSeconds(45);
        Assert.Equal(261.74m, await finnhub.GuncelFiyatAlAsync(Ornek.Aapl()));
        Assert.Single(isleyici.Istekler);

        // Dakika dolunca tekrar istek atılabilir.
        zaman.Simdi = Simdi.AddSeconds(61);
        Assert.Equal(500m, await finnhub.GuncelFiyatAlAsync(Msft()));
        Assert.Equal(2, isleyici.Istekler.Count);
    }

    [Theory]
    [InlineData("<html>Bakım</html>")]
    [InlineData("{\"c\":")]
    public async Task GecersizJson_FiyatAlinamadiException(string govde)
    {
        var isleyici = new SahteHttpIsleyici((_, _) => Task.FromResult(SahteHttpIsleyici.Json(govde)));

        var hata = await Assert.ThrowsAsync<FiyatAlinamadiException>(() => Saglayici(isleyici).GuncelFiyatAlAsync(Ornek.Aapl()));
        Assert.Contains("JSON", hata.Message);
    }

    [Fact]
    public async Task BilinmeyenSembol_SifirFiyat_FiyatAlinamadiException()
    {
        var isleyici = new SahteHttpIsleyici((_, _) =>
            Task.FromResult(SahteHttpIsleyici.Json("""{"c":0,"d":null,"dp":null,"h":0,"l":0,"o":0,"pc":0,"t":0}""")));

        await Assert.ThrowsAsync<FiyatAlinamadiException>(() => Saglayici(isleyici).GuncelFiyatAlAsync(Ornek.Aapl()));
    }

    [Fact]
    public async Task ZamanAsimi_FiyatAlinamadiException()
    {
        var isleyici = new SahteHttpIsleyici(async (_, iptal) =>
        {
            await Task.Delay(Timeout.Infinite, iptal);
            return SahteHttpIsleyici.Json("{}");
        });

        var hata = await Assert.ThrowsAsync<FiyatAlinamadiException>(() =>
            Saglayici(isleyici, zamanAsimi: TimeSpan.FromMilliseconds(100)).GuncelFiyatAlAsync(Ornek.Aapl()));
        Assert.Contains("yanıt vermedi", hata.Message);
    }

    [Fact]
    public async Task AgHatasi_MesajdaAnahtarGorunmez_VeHemenTekrarDenenmez()
    {
        var zaman = new SabitZaman(Simdi);
        var isleyici = new SahteHttpIsleyici((_, _) => throw new HttpRequestException($"bağlantı reddedildi token={TestAnahtari}"));
        var finnhub = Saglayici(isleyici, zaman: zaman);

        var hata = await Assert.ThrowsAsync<FiyatAlinamadiException>(() => finnhub.GuncelFiyatAlAsync(Ornek.Aapl()));
        Assert.DoesNotContain(TestAnahtari, hata.Message);

        zaman.Simdi = Simdi.AddSeconds(3);   // bir sonraki tick
        await Assert.ThrowsAsync<FiyatAlinamadiException>(() => finnhub.GuncelFiyatAlAsync(Ornek.Aapl()));
        Assert.Single(isleyici.Istekler);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AnahtarYoksa_IstekAtilmaz_FiyatAlinamadiException(string? anahtar)
    {
        var isleyici = BasariliFinnhub();
        var finnhub = Saglayici(isleyici, anahtar: anahtar);

        Assert.False(finnhub.AnahtarVar);
        var hata = await Assert.ThrowsAsync<FiyatAlinamadiException>(() => finnhub.GuncelFiyatAlAsync(Ornek.Aapl()));
        Assert.Contains(FinnhubFiyatSaglayici.AnahtarOrtamDegiskeni, hata.Message);
        Assert.Empty(isleyici.Istekler);
    }

    [Fact]
    public async Task AbdDisiVarlik_FiyatAlinamadiException()
    {
        var isleyici = BasariliFinnhub();
        await Assert.ThrowsAsync<FiyatAlinamadiException>(() => Saglayici(isleyici).GuncelFiyatAlAsync(Ornek.Thyao()));
        Assert.Empty(isleyici.Istekler);
    }

    [Fact]
    public async Task Bilesik_Finnhub429Verirse_AbdHissesiSimulasyonaDuser_UyariYazilir()
    {
        var piyasa = new SimuleFiyatSaglayici(seed: 1);   // örnek başlangıç AAPL = 230
        var isleyici = new SahteHttpIsleyici((_, _) =>
            Task.FromResult(SahteHttpIsleyici.Json("{}", HttpStatusCode.TooManyRequests)));
        var bilesik = new BilesikFiyatSaglayici(piyasa);
        bilesik.SaglayiciKaydet(Piyasa.ABD, Saglayici(isleyici, piyasa));

        Assert.Equal(230m, await bilesik.GuncelFiyatAlAsync(Ornek.Aapl()));
        Assert.Equal("Simülasyon", bilesik.KullanilanKaynaklar["AAPL"]);
        Assert.Contains("429", Assert.Single(bilesik.Uyarilar));
    }
}
