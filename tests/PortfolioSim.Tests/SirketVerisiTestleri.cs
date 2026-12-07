using System.Net;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Business.Sirket;
using PortfolioSim.Business.YapayZeka;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>
/// Finnhub şirket verisi (haber, analist, temel) ve varlık özetindeki yeri. Gerçek API'ye istek atılmaz:
/// SahteHttpIsleyici uçları taklit eder.
/// </summary>
public class SirketVerisiTestleri
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly Uri TemelAdres = new("https://finnhub.test/api/v1/");

    private static long Unix(int gunOnce) => Simdi.AddDays(-gunOnce).Date.AddHours(12).ToUnixTimeSecondsUtc();

    private static readonly string HaberlerJson = $$"""
        [
          {"datetime":{{Unix(3)}},"headline":"Üçüncü haber","source":"CNBC","url":"https://ornek.test/3"},
          {"datetime":{{Unix(1)}},"headline":"En yeni haber","source":"Reuters","url":"https://ornek.test/1"},
          {"datetime":{{Unix(2)}},"headline":"","source":"Boş","url":""},
          {"datetime":{{Unix(2)}},"headline":"İkinci haber","source":"Bloomberg","url":"https://ornek.test/2"},
          {"datetime":{{Unix(4)}},"headline":"Dördüncü haber","source":"Yahoo","url":"https://ornek.test/4"},
          {"datetime":{{Unix(5)}},"headline":"Beşinci haber","source":"MarketWatch","url":"https://ornek.test/5"},
          {"datetime":{{Unix(6)}},"headline":"Altıncı haber","source":"Reuters","url":"https://ornek.test/6"}
        ]
        """;

    private const string AnalistJson = """
        [
          {"buy":22,"hold":8,"period":"2026-10-01","sell":1,"strongBuy":12,"strongSell":0,"symbol":"AAPL"},
          {"buy":24,"hold":7,"period":"2026-11-01","sell":0,"strongBuy":13,"strongSell":0,"symbol":"AAPL"}
        ]
        """;

    private const string MetrikJson = """
        {"metric":{"52WeekHigh":288.62,"52WeekHighDate":"2026-10-30","52WeekLow":169.2101,"52WeekLowDate":"2026-04-08","peTTM":35.123},
         "metricType":"all","symbol":"AAPL"}
        """;

    private const string HedefJson = """
        {"lastUpdated":"2026-11-28 00:00:00","symbol":"AAPL","targetHigh":420,"targetLow":250,"targetMean":372.5,"targetMedian":375}
        """;

    /// <summary>Uç adına göre yanıt veren sahte Finnhub. Bir uç için verilen fonksiyon null dönerse normal yanıt gelir.</summary>
    private static SahteHttpIsleyici SahteFinnhub(string haberler = "", Func<string, HttpResponseMessage?>? ozel = null) => new((istek, _) =>
    {
        string yol = istek.RequestUri!.AbsolutePath;
        if (ozel?.Invoke(yol) is { } yanit)
            return Task.FromResult(yanit);
        string govde = yol.EndsWith("company-news") ? (haberler == "" ? HaberlerJson : haberler)
            : yol.EndsWith("stock/recommendation") ? AnalistJson
            : yol.EndsWith("stock/metric") ? MetrikJson
            : yol.EndsWith("stock/price-target") ? HedefJson
            : throw new InvalidOperationException("Beklenmeyen uç: " + yol);
        return Task.FromResult(SahteHttpIsleyici.Json(govde));
    });

    private static FinnhubSirketVerisiKaynagi Kaynak(SahteHttpIsleyici isleyici, SabitZaman? zaman = null, string? anahtar = "test-anahtari",
        int dakikadaEnFazla = 10) =>
        new(new HttpClient(isleyici), anahtar, zaman ?? new SabitZaman(Simdi), dakikadaEnFazlaIstek: dakikadaEnFazla, temelAdres: TemelAdres);

    // ================= Başarılı yanıt =================

    [Fact]
    public async Task Basarili_UcUcDeCozumlenir_HaberlerEnFazla5VeEnYeniOnce()
    {
        var isleyici = SahteFinnhub();
        var basliklar = new List<string?>();
        var kaynak = new FinnhubSirketVerisiKaynagi(new HttpClient(new BaslikKaydeden(isleyici, basliklar)), "test-anahtari",
            new SabitZaman(Simdi), temelAdres: TemelAdres);

        var veri = await kaynak.GetirAsync(Ornek.Aapl());

        Assert.True(veri.Destekleniyor);
        var haberler = veri.Haberler.Veri!;
        Assert.Equal(5, haberler.Count);                                   // 6 geçerli başlıktan 5'i
        Assert.Equal("En yeni haber", haberler[0].Baslik);
        Assert.Equal("Reuters", haberler[0].Kaynak);
        Assert.Equal("AAPL", haberler[0].Sembol);
        Assert.DoesNotContain(haberler, h => h.Baslik == "Altıncı haber"); // en eski düşer
        Assert.DoesNotContain(haberler, h => h.Kaynak == "Boş");           // başlıksız atlanır

        var analist = veri.Analist.Veri!;
        Assert.Equal(new DateOnly(2026, 11, 1), analist.Donem);             // en yeni dönem
        Assert.Equal((13, 24, 7, 0, 0), (analist.GucluAl, analist.Al, analist.Tut, analist.Sat, analist.GucluSat));
        Assert.Equal("Finnhub", analist.Kaynak);

        var temel = veri.Temel.Veri!;
        Assert.Equal(35.12m, temel.FiyatKazancOrani);
        Assert.Equal(288.62m, temel.Yuksek52Hafta);
        Assert.Equal(169.21m, temel.Dusuk52Hafta);
        Assert.Equal(new DateOnly(2026, 4, 8), temel.Dusuk52HaftaTarihi);

        var hedef = veri.FiyatHedefi.Veri!;
        Assert.Equal(372.5m, hedef.Ortalama);
        Assert.Equal((250m, 420m), (hedef.EnDusuk, hedef.EnYuksek));
        Assert.Equal(new DateOnly(2026, 11, 28), hedef.Tarih);

        // Haberler son 7 gün için istenir; anahtar adreste değil başlıkta.
        Assert.Contains(isleyici.Istekler, u => u.Query.Contains("from=2026-11-25&to=2026-12-02"));
        Assert.All(isleyici.Istekler, u => Assert.DoesNotContain("test-anahtari", u.ToString()));
        Assert.All(basliklar, b => Assert.Equal("test-anahtari", b));
    }

    [Fact]
    public async Task Onbellek_30DakikaIcindeTekrarIstekAtmaz_SonraYeniler()
    {
        var isleyici = SahteFinnhub();
        var zaman = new SabitZaman(Simdi);
        var kaynak = Kaynak(isleyici, zaman);

        await kaynak.GetirAsync(Ornek.Aapl());
        zaman.Simdi = Simdi.AddMinutes(29);
        await kaynak.GetirAsync(Ornek.Aapl());
        Assert.Equal(4, isleyici.Istekler.Count);   // dört uç birer kez

        zaman.Simdi = Simdi.AddMinutes(31);
        await kaynak.GetirAsync(Ornek.Aapl());
        Assert.Equal(8, isleyici.Istekler.Count);
    }

    // ================= Hatalar: sessizce atlanır =================

    [Fact]
    public async Task Hata429_UcAlinamadiOlur_SonrakiIstekBeklenir_UygulamaCokmez()
    {
        var isleyici = SahteFinnhub(ozel: yol => yol.EndsWith("stock/recommendation")
            ? SahteHttpIsleyici.Json("{}", HttpStatusCode.TooManyRequests)
            : null);
        var kaynak = Kaynak(isleyici);

        var veri = await kaynak.GetirAsync(Ornek.Aapl());

        Assert.True(veri.Haberler.Basarili);                     // 429'dan önceki uç etkilenmez
        Assert.Contains("429", veri.Analist.Hata);
        Assert.Contains("istek sınırı doldu", veri.Temel.Hata);  // 429'dan sonra 1 dk istek atılmaz
        Assert.Equal(2, isleyici.Istekler.Count);
    }

    [Fact]
    public async Task HizSiniri_DakikadakiSinirDolunca_IstekAtilmaz()
    {
        var isleyici = SahteFinnhub();
        var veri = await Kaynak(isleyici, dakikadaEnFazla: 2).GetirAsync(Ornek.Aapl());

        Assert.True(veri.Haberler.Basarili);
        Assert.True(veri.Analist.Basarili);
        Assert.Contains("istek sınırı doldu", veri.Temel.Hata);
        Assert.Equal(2, isleyici.Istekler.Count);
    }

    [Fact]
    public async Task BosHaberListesi_HataDegil_HaberYokDenir()
    {
        var kaynak = Kaynak(SahteFinnhub(haberler: "[]"));

        var veri = await kaynak.GetirAsync(Ornek.Aapl());
        string metin = await OzetMetni(veri);

        Assert.True(veri.Haberler.Basarili);
        Assert.Empty(veri.Haberler.Veri!);
        Assert.Contains("Son 7 günün haberleri: Bu dönemde haber bulunamadı (Finnhub yanıt verdi, liste boş; bu bir erişim hatası değildir).", metin);
        Assert.DoesNotContain("haberleri: bu veriye ulaşılamadı", metin);
        Assert.Equal(VarlikOzetiUreticisi.HaberBulunamadiMetni, VarlikOzetiUreticisi.HaberDurumu(veri, Piyasa.ABD));
    }

    [Fact]
    public async Task HaberUcuHata_UlasilamadiVeNedeni_BosListedenAyri()
    {
        var kaynak = Kaynak(SahteFinnhub(ozel: yol => yol.EndsWith("company-news")
            ? SahteHttpIsleyici.Json("{}", System.Net.HttpStatusCode.InternalServerError)
            : null));

        var veri = await kaynak.GetirAsync(Ornek.Aapl());
        string metin = await OzetMetni(veri);

        Assert.False(veri.Haberler.Basarili);
        Assert.Equal("Haberlere ulaşılamadı: Finnhub HTTP 500 döndürdü", VarlikOzetiUreticisi.HaberDurumu(veri, Piyasa.ABD));
        Assert.Contains("Son 7 günün haberleri: bu veriye ulaşılamadı (Finnhub HTTP 500 döndürdü).", metin);
        Assert.DoesNotContain(VarlikOzetiUreticisi.HaberBulunamadiMetni, metin);
        Assert.True(veri.Analist.Basarili);   // diğer uçlar etkilenmez
    }

    [Fact]
    public async Task HaberDurumu_HaberVarsaVeyaAbdDisiysaNull()
    {
        var veri = await Kaynak(SahteFinnhub()).GetirAsync(Ornek.Aapl());

        Assert.Null(VarlikOzetiUreticisi.HaberDurumu(veri, Piyasa.ABD));                      // haberler listelenir
        Assert.Null(VarlikOzetiUreticisi.HaberDurumu(SirketVerisi.Desteklenmeyen("THYAO"), Piyasa.BIST));
        Assert.Equal("Haberlere ulaşılamadı: şirket verisi kaynağı yok", VarlikOzetiUreticisi.HaberDurumu(null, Piyasa.ABD));
    }

    [Fact]
    public async Task TarihAraligi_Son7Gun_YyyyMmDd_HaftaSonunuKapsar()
    {
        // 07.12.2026 pazartesi: aralık önceki pazartesiden bugüne, hafta sonu içeride kalır (yalnızca hafta sonu değil).
        var pazartesi = new SabitZaman(new DateTimeOffset(2026, 12, 7, 8, 0, 0, TimeSpan.Zero));
        var isleyici = SahteFinnhub();

        await Kaynak(isleyici, pazartesi).GetirAsync(Ornek.Aapl());

        var haberIstegi = isleyici.Istekler.Single(u => u.AbsolutePath.EndsWith("company-news"));
        Assert.Equal("?symbol=AAPL&from=2026-11-30&to=2026-12-07", haberIstegi.Query);
    }

    [Fact]
    public async Task VarsayilanSinir_PiyasaGorunumundenSonra_UcHisseninHaberleriAlinir()
    {
        // Eski sınır (10/dk) burada üçüncü hissenin haberini Finnhub'a hiç göndermeden "istek sınırı doldu" yapıyordu.
        var kaynak = new FinnhubSirketVerisiKaynagi(new HttpClient(SahteFinnhub()), "test-anahtari", new SabitZaman(Simdi),
            temelAdres: TemelAdres);
        var abd = VarlikKatalogu.Olustur().Where(v => v.Piyasa == Piyasa.ABD).ToList();

        foreach (var v in abd)
            Assert.True((await kaynak.AnalistGetirAsync(v)).Basarili);   // piyasa görünümü: 5 analist isteği
        foreach (var v in abd.Take(3))
        {
            var veri = await kaynak.GetirAsync(v);
            Assert.True(veri.Haberler.Basarili, $"{v.Sembol}: {veri.Haberler.Hata}");
            Assert.True(veri.Temel.Basarili, $"{v.Sembol}: {veri.Temel.Hata}");
        }
        Assert.Equal(30, FinnhubSirketVerisiKaynagi.VarsayilanDakikalikSinir);
    }

    [Fact]
    public async Task Asistan_HaberNotuCevapMesajinaTasinir()
    {
        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), "TALIMAT",
            varlikOzetiKaynagi: (istek, _) => Task.FromResult<VarlikDegerlendirmesi?>(
                new(istek.Sembol, $"{VarlikOzetiUreticisi.Baslik}: {istek.Sembol}", [], HaberNotu: VarlikOzetiUreticisi.HaberBulunamadiMetni)));

        var cevap = await asistan.SorAsync("AAPL almamı önerir misin");

        Assert.Equal(["AAPL: Bu dönemde haber bulunamadı"], cevap.HaberNotlari);
    }

    [Fact]
    public async Task AgHatasiVeBozukJson_UcBazindaAlinamadi()
    {
        var isleyici = SahteFinnhub(ozel: yol =>
            yol.EndsWith("company-news") ? throw new HttpRequestException("Bağlantı kurulamadı")
            : yol.EndsWith("stock/metric") ? SahteHttpIsleyici.Json("{bozuk")
            : null);

        var veri = await Kaynak(isleyici).GetirAsync(Ornek.Aapl());

        Assert.Contains("bağlantı hatası", veri.Haberler.Hata);
        Assert.True(veri.Analist.Basarili);
        Assert.Contains("JSON", veri.Temel.Hata);
    }

    [Fact]
    public async Task AnahtarYoksa_HicIstekAtilmaz_HerUcNedeniyleAlinamadi()
    {
        var isleyici = SahteFinnhub();

        var veri = await Kaynak(isleyici, anahtar: null).GetirAsync(Ornek.Aapl());

        Assert.Empty(isleyici.Istekler);
        Assert.Contains("FINNHUB_API_KEY tanımlı değil", veri.Haberler.Hata);
        Assert.Contains("FINNHUB_API_KEY tanımlı değil", veri.Analist.Hata);
    }

    [Fact]
    public async Task FiyatHedefi403_PlandaKapali_SakinNot_YenidenIstekAtilmaz()
    {
        var isleyici = SahteFinnhub(ozel: yol => yol.EndsWith("stock/price-target")
            ? SahteHttpIsleyici.Json("""{"error":"You don't have access to this resource."}""", HttpStatusCode.Forbidden)
            : null);
        var zaman = new SabitZaman(Simdi);
        var kaynak = Kaynak(isleyici, zaman);

        var ilk = await kaynak.GetirAsync(Ornek.Aapl());
        zaman.Simdi = Simdi.AddMinutes(10);
        var ikinci = await kaynak.GetirAsync(Ornek.Msft());   // başka sembol: plan kısıtı uca bağlı

        Assert.True(ilk.FiyatHedefi.PlandaKapali);
        Assert.Equal(FinnhubSirketVerisiKaynagi.PlandaKapaliMetni, ilk.FiyatHedefi.Hata);   // hata kodu deÄil, sakin aÃ§Ä±klama
        Assert.True(ikinci.FiyatHedefi.PlandaKapali);
        Assert.Single(isleyici.Istekler, u => u.AbsolutePath.EndsWith("stock/price-target"));
        Assert.True(ilk.Analist.Basarili);   // diğer uçlar etkilenmez
    }

    // ================= BIST ve döviz =================

    [Fact]
    public async Task BistVarligi_UclarAtlanir_IstekAtilmaz_OzetEksikVeriyiSoyler()
    {
        var isleyici = SahteFinnhub();
        var kaynak = Kaynak(isleyici);

        var veri = await kaynak.GetirAsync(Ornek.Thyao());

        Assert.False(veri.Destekleniyor);
        Assert.Empty(isleyici.Istekler);
        Assert.Contains("kaynak yok", veri.Analist.Hata);

        var (hesap, _, fiyatlar) = PortfoyOzetiTestleri.OrnekPortfoy();
        var uretici = new VarlikOzetiUreticisi(new PortfoyHesaplayici(fiyatlar, Ornek.Kur(40m)), fiyatlar, Ornek.Kur(40m), 0.001m, kaynak);
        var b = await uretici.HesaplaAsync(Ornek.Thyao(), hesap, [], [], null, Simdi.UtcDateTime);
        string metin = VarlikOzetiUreticisi.MetneCevir(b, Simdi.UtcDateTime, await uretici.SirketVerisiGetirAsync("THYAO"));

        Assert.Contains("bu varlık için kaynak yok", metin);
        Assert.Contains("eksik olduğunu açıkça söyle", metin);
        Assert.Empty(isleyici.Istekler);
    }

    [Fact]
    public async Task DovizVarligi_SirketVerisiGetir_DesteklenmeyenDoner()
    {
        var isleyici = SahteFinnhub();
        var (_, _, fiyatlar) = PortfoyOzetiTestleri.OrnekPortfoy();
        var uretici = new VarlikOzetiUreticisi(new PortfoyHesaplayici(fiyatlar, Ornek.Kur()), fiyatlar, Ornek.Kur(), 0m, Kaynak(isleyici));

        var veri = await uretici.SirketVerisiGetirAsync("usdtry");

        Assert.False(veri!.Destekleniyor);
        Assert.Empty(isleyici.Istekler);
    }

    // ================= Özet metni: kaynak ve tarih =================

    [Fact]
    public async Task OzetMetni_AnalistKaynakVeTarihle_HaberlerKaynakVeTarihle()
    {
        var veri = await Kaynak(SahteFinnhub()).GetirAsync(Ornek.Aapl());

        string metin = await OzetMetni(veri);

        Assert.Contains("Analist görünümü (Finnhub, 01.11.2026 dönemi; asistanın görüşü değil, dış kaynak verisi): " +
                        "güçlü al 13, al 24, tut 7, sat 0, güçlü sat 0 (toplam 44 analist)", metin);
        Assert.Contains("Temel veriler (Finnhub, 02.12.2026 itibarıyla): F/K 35,12 | 52 hafta en yüksek 288,62 USD (30.10.2026)", metin);
        Assert.Contains("- 01.12.2026 · Reuters — En yeni haber", metin);
    }

    [Fact]
    public async Task OzetMetni_AlinamayanUc_UlasilamadiVeNedeniYazilir()
    {
        var isleyici = SahteFinnhub(ozel: yol => yol.EndsWith("stock/recommendation")
            ? SahteHttpIsleyici.Json("{}", HttpStatusCode.InternalServerError)
            : null);
        var veri = await Kaynak(isleyici).GetirAsync(Ornek.Aapl());

        string metin = await OzetMetni(veri);

        Assert.Contains("Analist görünümü: bu veriye ulaşılamadı (Finnhub HTTP 500", metin);
    }

    [Fact]
    public async Task OzetMetni_PlandaKapaliUc_HataDegilSakinNot()
    {
        var isleyici = SahteFinnhub(ozel: yol => yol.EndsWith("stock/recommendation")
            ? SahteHttpIsleyici.Json("{}", HttpStatusCode.Forbidden)
            : null);
        var veri = await Kaynak(isleyici).GetirAsync(Ornek.Aapl());

        string metin = await OzetMetni(veri);

        Assert.Contains("Analist görünümü: Finnhub ücretsiz planında kapalı.", metin);
        Assert.DoesNotContain("HTTP 403", metin);
    }

    [Fact]
    public async Task Asistan_HaberlerCevapMesajinaTasinir()
    {
        var veri = await Kaynak(SahteFinnhub()).GetirAsync(Ornek.Aapl());
        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), SistemTalimati.Olustur(0.001m),
            varlikOzetiKaynagi: async (istek, _) => new VarlikDegerlendirmesi(istek.Sembol, await OzetMetni(veri), veri.Haberler.Veri));

        var cevap = await asistan.SorAsync("AAPL almamı önerir misin");

        Assert.Equal(5, cevap.Haberler!.Count);
        Assert.StartsWith(SahteYapayZekaServisi.TavsiyeCumlesi, cevap.Metin);
        Assert.Contains("Finnhub, 01.11.2026", cevap.Metin);
    }

    /// <summary>Örnek portföy ve verilen şirket verisiyle AAPL özet metni.</summary>
    private static async Task<string> OzetMetni(SirketVerisi veri)
    {
        var (hesap, _, fiyatlar) = PortfoyOzetiTestleri.OrnekPortfoy();
        var b = await new VarlikOzetiUreticisi(new PortfoyHesaplayici(fiyatlar, Ornek.Kur(40m)), fiyatlar, Ornek.Kur(40m), 0.001m)
            .HesaplaAsync(Ornek.Aapl(), hesap, [], [], null, Simdi.UtcDateTime);
        return VarlikOzetiUreticisi.MetneCevir(b, Simdi.UtcDateTime, veri);
    }

    /// <summary>İstekteki X-Finnhub-Token başlığını kaydedip sahte işleyiciye ileten ara işleyici.</summary>
    private sealed class BaslikKaydeden(SahteHttpIsleyici ic, List<string?> basliklar) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage istek, CancellationToken iptal)
        {
            basliklar.Add(istek.Headers.TryGetValues("X-Finnhub-Token", out var d) ? d.Single() : null);
            return ic.GonderAsync(istek, iptal);
        }
    }
}

internal static class ZamanUzantilari
{
    public static long ToUnixTimeSecondsUtc(this DateTime utc) => new DateTimeOffset(utc, TimeSpan.Zero).ToUnixTimeSeconds();
}
