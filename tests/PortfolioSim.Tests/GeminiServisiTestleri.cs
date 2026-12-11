using System.Net;
using System.Text.Json;
using PortfolioSim.Business.YapayZeka;

namespace PortfolioSim.Tests;

/// <summary>
/// GeminiServisi'ni sahte HttpMessageHandler ile test eder; gerçek Gemini API'sine istek atılmaz.
/// Başarılı yanıt, 429, zaman aşımı, ağ hatası, anahtar yok → çevrimdışı yedeğe düşme.
/// </summary>
public class GeminiServisiTestleri
{
    private const string TestAnahtari = "test-anahtari-gercek-degil";
    private static readonly DateTimeOffset Simdi = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private static GeminiAyarlari Ayarlar(TimeSpan? zamanAsimi = null) =>
        new(new Uri("https://ornek.test/v1beta/"), "test-model", zamanAsimi ?? TimeSpan.FromSeconds(20));

    private static GeminiServisi Servis(SahteHttpIsleyici isleyici, string? anahtar = TestAnahtari,
        GeminiAyarlari? ayarlar = null, TimeProvider? zaman = null) =>
        new(new HttpClient(isleyici), anahtar, ayarlar ?? Ayarlar(), new SahteYapayZekaServisi(), zaman: zaman ?? new SabitZaman(Simdi));

    private static SahteHttpIsleyici BasariliGemini(string metin = "Limit emri, belirlediğin fiyatta işlem yapar.") => new((_, _) =>
        Task.FromResult(SahteHttpIsleyici.Json(
            $$"""{"candidates":[{"content":{"parts":[{"text":{{JsonSerializer.Serialize(metin)}}}],"role":"model"},"finishReason":"STOP"}]}""")));

    private static Task<string> SorAsync(GeminiServisi servis, string soru = "Limit emri nedir?", List<SohbetMesaji>? gecmis = null) =>
        servis.CevapUretAsync("TALIMAT", gecmis ?? new(), soru, CancellationToken.None);

    [Fact]
    public async Task BasariliYanit_MetinDoner_KaynakGemini_AnahtarBasliktaGider()
    {
        HttpRequestMessage? sonIstek = null;
        string? govde = null;
        var isleyici = new SahteHttpIsleyici(async (istek, iptal) =>
        {
            sonIstek = istek;
            govde = await istek.Content!.ReadAsStringAsync(iptal);
            return await BasariliGemini().GonderAsync(istek, iptal);
        });
        var servis = Servis(isleyici);

        string cevap = await SorAsync(servis);

        Assert.Equal("Limit emri, belirlediğin fiyatta işlem yapar.", cevap);
        Assert.Equal("Gemini", servis.AktifKaynak);
        Assert.Null(servis.SonHata);

        var adres = Assert.Single(isleyici.Istekler);
        Assert.Equal("https://ornek.test/v1beta/models/test-model:generateContent", adres.AbsoluteUri);   // ayardan gelir
        Assert.DoesNotContain(TestAnahtari, adres.AbsoluteUri);
        Assert.Equal(HttpMethod.Post, sonIstek!.Method);
        Assert.Equal(TestAnahtari, sonIstek.Headers.GetValues("x-goog-api-key").Single());
        Assert.Contains("\"systemInstruction\":{\"parts\":[{\"text\":\"TALIMAT\"}]}", govde);
    }

    [Fact]
    public async Task Gecmis_RolleriyleSiraylaGider_YeniSoruEnSonda()
    {
        string? govde = null;
        var isleyici = new SahteHttpIsleyici(async (istek, iptal) =>
        {
            govde = await istek.Content!.ReadAsStringAsync(iptal);
            return await BasariliGemini().GonderAsync(istek, iptal);
        });
        var gecmis = new List<SohbetMesaji> { SohbetMesaji.Kullanicidan("ilk soru"), SohbetMesaji.Asistandan("ilk cevap", "Gemini") };

        await SorAsync(Servis(isleyici), "ikinci soru", gecmis);

        var icerikler = JsonDocument.Parse(govde!).RootElement.GetProperty("contents").EnumerateArray()
            .Select(i => (Rol: i.GetProperty("role").GetString()!, Metin: i.GetProperty("parts")[0].GetProperty("text").GetString()!))
            .ToList();
        Assert.Equal(new[] { ("user", "ilk soru"), ("model", "ilk cevap"), ("user", "ikinci soru") }, icerikler);
    }

    [Fact]
    public async Task Kota429_YedegeDuser_BirDakikaTekrarDenemez()
    {
        var zaman = new SabitZaman(Simdi);
        var isleyici = new SahteHttpIsleyici((_, _) =>
            Task.FromResult(SahteHttpIsleyici.Json("""{"error":{"code":429}}""", HttpStatusCode.TooManyRequests)));
        var servis = Servis(isleyici, zaman: zaman);

        string cevap = await SorAsync(servis);

        Assert.Contains("limit fiyatına", cevap);              // şablon cevap geldi, çökmedi
        Assert.Equal("Çevrimdışı yedek", servis.AktifKaynak);
        Assert.Contains("429", servis.SonHata);

        zaman.Simdi = Simdi.AddSeconds(30);
        await SorAsync(servis);
        Assert.Single(isleyici.Istekler);                     // bekleme sürerken Gemini'ye gidilmedi

        zaman.Simdi = Simdi.AddMinutes(1).AddSeconds(1);
        await SorAsync(servis);
        Assert.Equal(2, isleyici.Istekler.Count);             // süre dolunca yeniden denendi
    }

    [Fact]
    public async Task ZamanAsimi_YedegeDuser()
    {
        var isleyici = new SahteHttpIsleyici(async (_, iptal) =>
        {
            await Task.Delay(Timeout.Infinite, iptal);        // sunucu hiç cevap vermiyor
            return SahteHttpIsleyici.Json("{}");
        });
        var servis = Servis(isleyici, ayarlar: Ayarlar(zamanAsimi: TimeSpan.FromMilliseconds(50)));

        string cevap = await SorAsync(servis);

        Assert.Contains("limit fiyatına", cevap);
        Assert.Equal("Çevrimdışı yedek", servis.AktifKaynak);
        Assert.Contains("yanıt vermedi", servis.SonHata);
    }

    [Fact]
    public async Task AnahtarYok_HicIstekAtilmaz_YedekCevaplar()
    {
        var isleyici = BasariliGemini();
        var servis = Servis(isleyici, anahtar: "  ");

        Assert.False(servis.Kullanilabilir);
        Assert.Equal("Çevrimdışı yedek", servis.AktifKaynak);   // daha soru sorulmadan gösterge doğru

        string cevap = await SorAsync(servis, "Stop emri ne işe yarar?");

        Assert.Contains("zararı sınırlamak", cevap);
        Assert.Empty(isleyici.Istekler);
        Assert.Equal("GEMINI_API_KEY tanımlı değil", servis.SonHata);
    }

    [Fact]
    public async Task AyarYok_HicIstekAtilmaz_NedeniSoylenir()
    {
        var isleyici = BasariliGemini();
        var servis = new GeminiServisi(new HttpClient(isleyici), TestAnahtari, ayarlar: null, ayarHatasi: "yapayzeka.json okunamadı");

        await SorAsync(servis);

        Assert.Empty(isleyici.Istekler);
        Assert.Equal("yapayzeka.json okunamadı", servis.SonHata);
    }

    [Fact]
    public async Task AgHatasi_YedegeDuser_AnahtarMesajdaGorunmez()
    {
        var isleyici = new SahteHttpIsleyici((_, _) =>
            throw new HttpRequestException($"bağlantı kurulamadı ({TestAnahtari})"));
        var servis = Servis(isleyici);

        await SorAsync(servis);

        Assert.Equal("Çevrimdışı yedek", servis.AktifKaynak);
        Assert.Contains("bağlantı hatası", servis.SonHata);
        Assert.DoesNotContain(TestAnahtari, servis.SonHata);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "geçersiz")]
    [InlineData(HttpStatusCode.InternalServerError, "HTTP 500")]
    public async Task HttpHatasi_YedegeDuser(HttpStatusCode kod, string beklenen)
    {
        var servis = Servis(new SahteHttpIsleyici((_, _) => Task.FromResult(SahteHttpIsleyici.Json("{}", kod))));

        await SorAsync(servis);

        Assert.Equal("Çevrimdışı yedek", servis.AktifKaynak);
        Assert.Contains(beklenen, servis.SonHata);
    }

    [Theory]
    [InlineData("bozuk json", "geçerli JSON değil")]
    [InlineData("""{"promptFeedback":{"blockReason":"SAFETY"}}""", "SAFETY")]
    public async Task BozukVeyaBosYanit_YedegeDuser(string govde, string beklenen)
    {
        var servis = Servis(new SahteHttpIsleyici((_, _) => Task.FromResult(SahteHttpIsleyici.Json(govde))));

        await SorAsync(servis);

        Assert.Equal("Çevrimdışı yedek", servis.AktifKaynak);
        Assert.Contains(beklenen, servis.SonHata);
    }

    [Fact]
    public async Task YedektenSonraGeminiDuzelirse_KaynakYenidenGemini()
    {
        bool hata = true;
        var isleyici = new SahteHttpIsleyici((istek, iptal) => hata
            ? Task.FromResult(SahteHttpIsleyici.Json("{}", HttpStatusCode.ServiceUnavailable))
            : BasariliGemini().GonderAsync(istek, iptal));
        var servis = Servis(isleyici);

        await SorAsync(servis);
        Assert.Equal("Çevrimdışı yedek", servis.AktifKaynak);

        hata = false;
        await SorAsync(servis);
        Assert.Equal("Gemini", servis.AktifKaynak);
        Assert.Null(servis.SonHata);
    }

    [Fact]
    public async Task KullaniciIptalEderse_YedegeDusmez_IptalIletilir()
    {
        var isleyici = new SahteHttpIsleyici(async (_, iptal) =>
        {
            await Task.Delay(Timeout.Infinite, iptal);
            return SahteHttpIsleyici.Json("{}");
        });
        var servis = Servis(isleyici);
        using var iptal = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            servis.CevapUretAsync("TALIMAT", new(), "soru", iptal.Token));
    }

    [Fact]
    public async Task DusunmeParcalari_CevabaKatilmaz()
    {
        var servis = Servis(new SahteHttpIsleyici((_, _) => Task.FromResult(SahteHttpIsleyici.Json(
            """{"candidates":[{"content":{"parts":[{"text":"iç düşünce","thought":true},{"text":"Asıl cevap."}]}}]}"""))));

        Assert.Equal("Asıl cevap.", await SorAsync(servis));
    }

    [Fact]
    public async Task AsistanServisi_GeminiIle_KaynagiMesajaYazar()
    {
        var asistan = new AsistanServisi(Servis(BasariliGemini("Cevap")), "TALIMAT");

        var mesaj = await asistan.SorAsync("Limit emri nedir?");

        Assert.Equal("Cevap", mesaj.Metin);
        Assert.Equal("Gemini", mesaj.Kaynak);
        Assert.Equal("Gemini", asistan.AktifKaynak);
    }

    [Fact]
    public void Ayarlar_DosyadanOkunur_EksikseNedenVerir()
    {
        string klasor = Path.Combine(Path.GetTempPath(), "portfoysim-test-" + Guid.NewGuid());
        Directory.CreateDirectory(klasor);
        try
        {
            string dosya = Path.Combine(klasor, "yapayzeka.json");
            File.WriteAllText(dosya, """{"Gemini":{"UcNokta":"https://ornek.test/v1","Model":"m1","ZamanAsimiSaniye":7}}""");

            var ayarlar = GeminiAyarlari.Oku(out string? hata, dosya);

            if (Environment.GetEnvironmentVariable(GeminiAyarlari.ModelOrtamDegiskeni) is null &&
                Environment.GetEnvironmentVariable(GeminiAyarlari.UcNoktaOrtamDegiskeni) is null)
            {
                Assert.Null(hata);
                Assert.Equal("https://ornek.test/v1/", ayarlar!.UcNokta.AbsoluteUri);   // sondaki "/" eklenir
                Assert.Equal("m1", ayarlar.Model);
                Assert.Equal(TimeSpan.FromSeconds(7), ayarlar.ZamanAsimi);

                File.WriteAllText(dosya, "{ bozuk");
                Assert.Null(GeminiAyarlari.Oku(out hata, dosya));
                Assert.Contains("okunamadı", hata);

                Assert.Null(GeminiAyarlari.Oku(out hata, Path.Combine(klasor, "yok.json")));
                Assert.Contains("tanımlı değil", hata);
            }
        }
        finally
        {
            Directory.Delete(klasor, recursive: true);
        }
    }

    [Fact]
    public void Ayarlar_ProjeylePaylasilanDosyaCiktiKlasorundeVar()
    {
        // yapayzeka.json Business projesinden çıktı klasörüne kopyalanır; anahtar içermez.
        string dosya = Path.Combine(AppContext.BaseDirectory, GeminiAyarlari.DosyaAdi);
        Assert.True(File.Exists(dosya));
        Assert.DoesNotContain("key", File.ReadAllText(dosya), StringComparison.OrdinalIgnoreCase);
    }

    // ================= Doğal dille emir: yapılandırılmış JSON =================

    [Fact]
    public async Task JsonUret_SemaVeJsonTuruIstegeKonur_GecmisGonderilmez()
    {
        string? govde = null;
        const string ModelJsonu = """{"sembol":"AAPL","yon":"Al","emirTuru":"Limit","adet":5,"fiyat":340}""";
        var isleyici = new SahteHttpIsleyici(async (istek, iptal) =>
        {
            govde = await istek.Content!.ReadAsStringAsync(iptal);
            return await BasariliGemini(ModelJsonu).GonderAsync(istek, iptal);
        });
        var servis = Servis(isleyici);

        string json = await servis.JsonUretAsync("TALIMAT", "AAPL'yi 340 dolardan 5 adet al", EmirTaslagiAyiklayici.Sema, CancellationToken.None);

        Assert.Equal(ModelJsonu, json);
        Assert.Equal("Gemini", servis.AktifKaynak);
        using var belge = JsonDocument.Parse(govde!);
        var ayar = belge.RootElement.GetProperty("generationConfig");
        Assert.Equal("application/json", ayar.GetProperty("responseMimeType").GetString());
        Assert.Equal(0, ayar.GetProperty("temperature").GetDouble());
        var sema = ayar.GetProperty("responseSchema");
        Assert.Equal("OBJECT", sema.GetProperty("type").GetString());
        Assert.Equal(["Al", "Sat"], sema.GetProperty("properties").GetProperty("yon").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
        Assert.Single(belge.RootElement.GetProperty("contents").EnumerateArray());   // yalnızca emir cümlesi
    }

    [Fact]
    public async Task JsonUret_AnahtarYoksa_CevrimdisiYedekKurallarlaAyiklar()
    {
        var isleyici = BasariliGemini();
        var servis = Servis(isleyici, anahtar: null);

        string json = await servis.JsonUretAsync("TALIMAT", "AAPL'yi 340 dolardan 5 adet al", EmirTaslagiAyiklayici.Sema, CancellationToken.None);

        Assert.Empty(isleyici.Istekler);
        Assert.Equal(SahteYapayZekaServisi.Ad, servis.AktifKaynak);
        Assert.Equal(new HamEmirTaslagi("AAPL", "Al", "Limit", 5m, 340m), EmirTaslagiAyiklayici.JsonuCoz(json));
    }

    [Fact]
    public async Task JsonUret_Sunucu500_YedegeDuser()
    {
        var servis = Servis(new SahteHttpIsleyici((_, _) => Task.FromResult(SahteHttpIsleyici.Json("{}", HttpStatusCode.InternalServerError))));

        string json = await servis.JsonUretAsync("TALIMAT", "THYAO'dan 10 adet al", EmirTaslagiAyiklayici.Sema, CancellationToken.None);

        Assert.Equal(SahteYapayZekaServisi.Ad, servis.AktifKaynak);
        Assert.Equal("Piyasa", EmirTaslagiAyiklayici.JsonuCoz(json)!.EmirTuru);
    }
}
