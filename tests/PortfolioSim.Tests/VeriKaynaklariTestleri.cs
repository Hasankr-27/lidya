using System.Net;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>
/// Uygulamanın kaynak kurulumunu (VeriKaynaklari) uçtan uca dener: ABD → Finnhub, Döviz → TCMB, BIST → simülasyon.
/// Tek bir sahte HTTP işleyici adrese bakıp TCMB veya Finnhub gibi yanıt verir; gerçek ağa çıkılmaz.
/// </summary>
public class VeriKaynaklariTestleri
{
    private static readonly DateTimeOffset Simdi = new(2026, 11, 27, 16, 0, 0, TimeSpan.Zero);

    private static Varlik UsdTry() => new("USDTRY", "ABD Doları / Türk Lirası", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY);

    /// <summary>tcmb.gov.tr → today.xml, finnhub.io → quote yanıtı. Diğer her şey hata.</summary>
    private static SahteHttpIsleyici IkiKaynak(bool tcmbCalisiyor = true, bool finnhubCalisiyor = true) => new((istek, iptal) =>
    {
        string host = istek.RequestUri!.Host;
        if (host == "www.tcmb.gov.tr")
            return tcmbCalisiyor
                ? Task.FromResult(TcmbKurServisiTestleri.Xml(TcmbKurServisiTestleri.OrnekXml()))
                : throw new HttpRequestException("TCMB'ye ulaşılamadı");
        if (host == "finnhub.io")
            return finnhubCalisiyor
                ? FinnhubFiyatSaglayiciTestleri.BasariliFinnhub().GonderAsync(istek, iptal)
                : Task.FromResult(SahteHttpIsleyici.Json("{}", HttpStatusCode.TooManyRequests));
        throw new InvalidOperationException($"Beklenmeyen adres: {istek.RequestUri}");
    });

    private static VeriKaynaklari Kur(SahteHttpIsleyici isleyici, string? finnhubAnahtari) =>
        VeriKaynaklari.Kur(new HttpClient(isleyici), new SimuleFiyatSaglayici(seed: 1), kurOnbellegi: null,
            finnhubAnahtari, zaman: new SabitZaman(Simdi));

    [Fact]
    public async Task HerPiyasa_DogruKaynaktanGelir_KaynakAdlariArayuzIcinHazir()
    {
        var isleyici = IkiKaynak();
        var kaynaklar = Kur(isleyici, "test-anahtari");
        await kaynaklar.GunlukKur.KurlariGetirAsync();

        Assert.Equal(261.74m, await kaynaklar.Fiyatlar.GuncelFiyatAlAsync(Ornek.Aapl()));
        Assert.Equal(50.7220m, await kaynaklar.Fiyatlar.GuncelFiyatAlAsync(UsdTry()));
        Assert.Equal(300m, await kaynaklar.Fiyatlar.GuncelFiyatAlAsync(Ornek.Thyao()));   // örnek başlangıç değeri

        var k = kaynaklar.Fiyatlar.KullanilanKaynaklar;
        Assert.Equal("Finnhub + simüle gün içi hareket", k["AAPL"]);
        Assert.Equal("TCMB + simüle gün içi hareket", k["USDTRY"]);
        Assert.Equal("Simülasyon", k["THYAO"]);
        Assert.Equal(3, kaynaklar.Fiyatlar.Gunluk.Count);   // her sembolün kaynağı bir kez günlüğe yazıldı
        Assert.Empty(kaynaklar.Fiyatlar.Uyarilar);

        // Kur çevirisi TCMB'den: 10 USD = 507,22 TL
        Assert.Equal(507.22m, kaynaklar.KurServisi.Cevir(10m, ParaBirimi.USD, ParaBirimi.TRY));
        Assert.Single(isleyici.Istekler, u => u.Host == "www.tcmb.gov.tr");   // TCMB'ye tek istek
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task FinnhubAnahtariYoksa_AbdHisseleriSessizceSimulasyondanGelir(string? anahtar)
    {
        var isleyici = IkiKaynak();
        var kaynaklar = Kur(isleyici, anahtar);

        Assert.Null(kaynaklar.Finnhub);
        Assert.Equal(230m, await kaynaklar.Fiyatlar.GuncelFiyatAlAsync(Ornek.Aapl()));   // örnek başlangıç değeri
        Assert.Equal("Simülasyon", kaynaklar.Fiyatlar.KullanilanKaynaklar["AAPL"]);
        Assert.Empty(kaynaklar.Fiyatlar.Uyarilar);                      // sessiz: hata/uyarı yok
        Assert.DoesNotContain(isleyici.Istekler, u => u.Host == "finnhub.io");
    }

    [Fact]
    public async Task GercekKaynaklarHataVerirse_HerBiriSimulasyonaDuser_KaynakVeUyariYazilir()
    {
        var kaynaklar = Kur(IkiKaynak(tcmbCalisiyor: false, finnhubCalisiyor: false), "test-anahtari");

        Assert.Equal(230m, await kaynaklar.Fiyatlar.GuncelFiyatAlAsync(Ornek.Aapl()));
        Assert.Equal(41m, await kaynaklar.Fiyatlar.GuncelFiyatAlAsync(UsdTry()));

        Assert.Equal("Simülasyon", kaynaklar.Fiyatlar.KullanilanKaynaklar["AAPL"]);
        Assert.Equal("Simülasyon", kaynaklar.Fiyatlar.KullanilanKaynaklar["USDTRY"]);
        Assert.Equal(2, kaynaklar.Fiyatlar.Uyarilar.Count);
        Assert.Contains(kaynaklar.Fiyatlar.Uyarilar, u => u.Contains("Finnhub") && u.Contains("429"));
        Assert.Contains(kaynaklar.Fiyatlar.Uyarilar, u => u.Contains("TCMB"));

        // Çeviri de simüle kura düşer (USDTRY örnek başlangıç 41).
        Assert.Equal(410m, kaynaklar.KurServisi.Cevir(10m, ParaBirimi.USD, ParaBirimi.TRY));
    }

    [Fact]
    public async Task FrankfurterTakilabilir_GerisiDegismez()
    {
        // Çok biçimlilik: kur servisi olarak Frankfurter verilince döviz kaynağı onun adını alır.
        var http = new HttpClient(SahteHttpIsleyici.BasariliFrankfurter());
        var piyasa = new SimuleFiyatSaglayici(seed: 1);
        var kaynaklar = VeriKaynaklari.Kur(http, piyasa, null, finnhubAnahtari: null,
            gunlukKur: new FrankfurterKurServisi(http, zaman: new SabitZaman(Simdi)));

        Assert.Equal(50.63215m, await kaynaklar.Fiyatlar.GuncelFiyatAlAsync(UsdTry()));
        Assert.Equal("Frankfurter/TCMB + simüle gün içi hareket", kaynaklar.Fiyatlar.KullanilanKaynaklar["USDTRY"]);
    }
}
