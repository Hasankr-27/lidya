using System.Net;
using System.Text.RegularExpressions;
using PortfolioSim.Business.Gunluk;
using PortfolioSim.Business.YapayZeka;
using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Tests;

/// <summary>
/// Asistanın çevrimdışı yedeğe düşme nedenleri: her hata türü için doğru tür ve kısa sebep üretilir,
/// neden günlüğe zaman damgasıyla yazılır, "Yeniden dene" Gemini'ye geri bağlanır. Gerçek API'ye istek atılmaz.
/// </summary>
public class YedekNedeniTestleri
{
    private const string TestAnahtari = "test-anahtari-gercek-degil";
    private static readonly DateTimeOffset Simdi = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    private static GeminiAyarlari Ayarlar(TimeSpan? zamanAsimi = null) =>
        new(new Uri("https://ornek.test/v1beta/"), "test-model", zamanAsimi ?? TimeSpan.FromSeconds(20));

    private static GeminiServisi Servis(SahteHttpIsleyici isleyici, string? anahtar = TestAnahtari, GeminiAyarlari? ayarlar = null,
        IUygulamaGunlugu? gunluk = null, Func<string?>? anahtarKaynagi = null, TimeProvider? zaman = null) =>
        new(new HttpClient(isleyici), anahtar, ayarlar ?? Ayarlar(), new SahteYapayZekaServisi(),
            zaman: zaman ?? new SabitZaman(Simdi), gunluk: gunluk, anahtarKaynagi: anahtarKaynagi);

    private static SahteHttpIsleyici Yanit(HttpStatusCode kod, string govde = "{}") =>
        new((_, _) => Task.FromResult(SahteHttpIsleyici.Json(govde, kod)));

    private static SahteHttpIsleyici Basarili() =>
        Yanit(HttpStatusCode.OK, """{"candidates":[{"content":{"parts":[{"text":"tamam"}]}}]}""");

    private static Task<string> SorAsync(GeminiServisi servis) =>
        servis.CevapUretAsync("TALIMAT", new(), "Limit emri nedir?", CancellationToken.None);

    /// <summary>Günlüğü bellekte tutar; testler ne yazıldığına bakar.</summary>
    private sealed class BellekGunlugu : IUygulamaGunlugu
    {
        public List<string> Satirlar { get; } = new();
        public void Yaz(string kaynak, string mesaj) => Satirlar.Add($"[{kaynak}] {mesaj}");
    }

    // ================= Her hata türü → doğru neden =================

    public static TheoryData<HttpStatusCode, string, YapayZekaHataTuru, string> HttpHatalari => new()
    {
        { HttpStatusCode.Unauthorized, "{}", YapayZekaHataTuru.GecersizAnahtar, "401 geçersiz anahtar" },
        { HttpStatusCode.Forbidden, "{}", YapayZekaHataTuru.GecersizAnahtar, "401 geçersiz anahtar" },
        // Gemini geçersiz anahtarda çoğunlukla 400 + API_KEY_INVALID döndürür.
        {
            HttpStatusCode.BadRequest,
            """{"error":{"code":400,"message":"API key not valid. Please pass a valid API key.","status":"INVALID_ARGUMENT","details":[{"reason":"API_KEY_INVALID"}]}}""",
            YapayZekaHataTuru.GecersizAnahtar, "401 geçersiz anahtar"
        },
        { HttpStatusCode.BadRequest, """{"error":{"code":400,"message":"bozuk istek"}}""", YapayZekaHataTuru.SunucuHatasi, "sunucu hatası" },
        { HttpStatusCode.TooManyRequests, """{"error":{"code":429}}""", YapayZekaHataTuru.Kota, "429 kota" },
        { HttpStatusCode.InternalServerError, "{}", YapayZekaHataTuru.SunucuHatasi, "sunucu hatası" },
        { HttpStatusCode.ServiceUnavailable, "sunucu meşgul", YapayZekaHataTuru.SunucuHatasi, "sunucu hatası" },
    };

    [Theory]
    [MemberData(nameof(HttpHatalari))]
    public async Task HttpHatasi_DogruNedenUretilir(HttpStatusCode kod, string govde, YapayZekaHataTuru tur, string kisa)
    {
        var servis = Servis(Yanit(kod, govde));

        await SorAsync(servis);

        Assert.Equal("Çevrimdışı yedek", servis.AktifKaynak);
        Assert.Equal(tur, servis.SonNeden!.Tur);
        Assert.Equal(kisa, servis.SonNeden.KisaMetin);
        Assert.Contains($"HTTP {(int)kod}", servis.SonNeden.Ayrinti);
        Assert.Equal(Simdi, servis.SonNeden.Zaman);
    }

    [Fact]
    public async Task AnahtarYok_NedenAnahtarYok_DahaSoruSorulmadan()
    {
        var isleyici = Basarili();
        var servis = Servis(isleyici, anahtar: null);

        Assert.Equal(YapayZekaHataTuru.AnahtarYok, servis.SonNeden!.Tur);   // gösterge açılışta doğru
        Assert.Equal("anahtar yok", servis.SonNeden.KisaMetin);

        await SorAsync(servis);

        Assert.Empty(isleyici.Istekler);
        Assert.Equal(YapayZekaHataTuru.AnahtarYok, servis.SonNeden!.Tur);
    }

    [Fact]
    public async Task AyarYok_NedenAyarHatasi()
    {
        var servis = new GeminiServisi(new HttpClient(Basarili()), TestAnahtari, ayarlar: null, ayarHatasi: "yapayzeka.json okunamadı");

        await SorAsync(servis);

        Assert.Equal(YapayZekaHataTuru.AyarHatasi, servis.SonNeden!.Tur);
        Assert.Equal("yapayzeka.json okunamadı", servis.SonNeden.Ayrinti);
    }

    [Fact]
    public async Task ZamanAsimi_NedenZamanAsimi()
    {
        var isleyici = new SahteHttpIsleyici(async (_, iptal) =>
        {
            await Task.Delay(Timeout.Infinite, iptal);
            return SahteHttpIsleyici.Json("{}");
        });
        var servis = Servis(isleyici, ayarlar: Ayarlar(TimeSpan.FromMilliseconds(50)));

        await SorAsync(servis);

        Assert.Equal(YapayZekaHataTuru.ZamanAsimi, servis.SonNeden!.Tur);
        Assert.Equal("zaman aşımı", servis.SonNeden.KisaMetin);
    }

    [Fact]
    public async Task AgHatasi_NedenAgHatasi_AnahtarGorunmez()
    {
        var servis = Servis(new SahteHttpIsleyici((_, _) => throw new HttpRequestException($"ad çözülemedi ({TestAnahtari})")));

        await SorAsync(servis);

        Assert.Equal(YapayZekaHataTuru.AgHatasi, servis.SonNeden!.Tur);
        Assert.Equal("ağ hatası", servis.SonNeden.KisaMetin);
        Assert.DoesNotContain(TestAnahtari, servis.SonNeden.Ayrinti);
    }

    [Theory]
    [InlineData("bozuk json")]
    [InlineData("""{"promptFeedback":{"blockReason":"SAFETY"}}""")]
    public async Task BosYaDaBozukYanit_NedenBozukYanit(string govde)
    {
        var servis = Servis(Yanit(HttpStatusCode.OK, govde));

        await SorAsync(servis);

        Assert.Equal(YapayZekaHataTuru.BozukYanit, servis.SonNeden!.Tur);
    }

    [Fact]
    public async Task KotaBeklemesindeyken_NedenYineKota()
    {
        var zaman = new SabitZaman(Simdi);
        var servis = Servis(Yanit(HttpStatusCode.TooManyRequests), zaman: zaman);

        await SorAsync(servis);
        zaman.Simdi = Simdi.AddSeconds(20);
        await SorAsync(servis);   // istek atılmadan yedek

        Assert.Equal(YapayZekaHataTuru.Kota, servis.SonNeden!.Tur);
        Assert.Equal(Simdi.AddSeconds(20), servis.SonNeden.Zaman);
    }

    [Fact]
    public async Task HataGovdesindekiMesaj_AyrintiyaEklenir_AnahtarMaskelenir()
    {
        var servis = Servis(Yanit(HttpStatusCode.BadRequest,
            $$$"""{"error":{"code":400,"message":"API key {{{TestAnahtari}}} not valid.","details":[{"reason":"API_KEY_INVALID"}]}}"""));

        await SorAsync(servis);

        Assert.Contains("API key *** not valid.", servis.SonNeden!.Ayrinti);
        Assert.DoesNotContain(TestAnahtari, servis.SonNeden.Ayrinti);
    }

    [Fact]
    public void HerTurunKisaMetniVarVeFarkli()
    {
        var metinler = Enum.GetValues<YapayZekaHataTuru>().Select(YedekNedeni.KisaMetinOlustur).ToList();

        Assert.DoesNotContain("bilinmeyen hata", metinler);            // her türün kendi metni var
        Assert.Equal(metinler.Count, metinler.Distinct().Count());     // kullanıcı türleri birbirinden ayırabilir
    }

    // ================= Günlük =================

    [Fact]
    public async Task YedegeDusme_GunlugeKisaSebepVeAyrintiylaYazilir_GeriDonusDeYazilir()
    {
        bool hata = true;
        var gunluk = new BellekGunlugu();
        var isleyici = new SahteHttpIsleyici((istek, iptal) => hata
            ? Task.FromResult(SahteHttpIsleyici.Json("{}", HttpStatusCode.TooManyRequests))
            : Basarili().GonderAsync(istek, iptal));
        var zaman = new SabitZaman(Simdi);
        var servis = Servis(isleyici, gunluk: gunluk, zaman: zaman);

        await SorAsync(servis);
        hata = false;
        zaman.Simdi = Simdi.AddMinutes(2);   // kota beklemesi bitti
        await SorAsync(servis);

        Assert.Equal(2, gunluk.Satirlar.Count);
        Assert.Equal("[Asistan] Çevrimdışı yedeğe düşüldü [429 kota]: Gemini kotası aşıldı (HTTP 429)", gunluk.Satirlar[0]);
        Assert.StartsWith("[Asistan] Gemini yeniden yanıt veriyor", gunluk.Satirlar[1]);
    }

    [Fact]
    public void AnahtarYoksa_AcilistaGunlugeYazilir()
    {
        var gunluk = new BellekGunlugu();

        Servis(Basarili(), anahtar: null, gunluk: gunluk);

        Assert.Equal("[Asistan] Açılışta Gemini kullanılamıyor [anahtar yok]: GEMINI_API_KEY tanımlı değil", Assert.Single(gunluk.Satirlar));
    }

    [Fact]
    public async Task GeminiCalisirken_GunlugeBirSeyYazilmaz()
    {
        var gunluk = new BellekGunlugu();

        await SorAsync(Servis(Basarili(), gunluk: gunluk));

        Assert.Empty(gunluk.Satirlar);
    }

    [Fact]
    public void DosyaGunlugu_ZamanDamgasiylaSatirEkler()
    {
        string dosya = Path.Combine(Path.GetTempPath(), $"portfoysim-gunluk-{Guid.NewGuid()}.log");
        try
        {
            var gunluk = new DosyaGunlugu(dosya);
            gunluk.Yaz("Asistan", "birinci");
            gunluk.Yaz("Asistan", "iki\nsatır");   // tek satıra indirilir

            var satirlar = File.ReadAllLines(dosya);
            Assert.Equal(2, satirlar.Length);
            Assert.Matches(new Regex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} \[Asistan\] birinci$"), satirlar[0]);
            Assert.EndsWith("[Asistan] iki satır", satirlar[1]);
        }
        finally
        {
            File.Delete(dosya);
        }
    }

    [Fact]
    public void DosyaGunlugu_SatirBicimi()
    {
        var zaman = new DateTimeOffset(2026, 12, 7, 14, 5, 31, TimeSpan.FromHours(3));

        Assert.Equal("2026-12-07 14:05:31 [Asistan] mesaj", DosyaGunlugu.SatirOlustur(zaman, "Asistan", "mesaj"));
    }

    [Fact]
    public void DosyaGunlugu_SiniriGecinceDondurulur_EnFazlaBirEskiDosyaKalir()
    {
        string dosya = Path.Combine(Path.GetTempPath(), $"portfoysim-gunluk-{Guid.NewGuid()}.log");
        var gunluk = new DosyaGunlugu(dosya, enBuyukBoyut: 200);
        try
        {
            for (int i = 0; i < 20; i++)
                gunluk.Yaz("Fiyat", $"satır {i:00} " + new string('x', 40));   // her satır ~80 bayt

            Assert.True(File.Exists(gunluk.EskiYol));
            Assert.True(new FileInfo(dosya).Length < 200 + 100);           // sınır + en fazla bir satır
            Assert.True(new FileInfo(gunluk.EskiYol).Length < 200 + 100);
            Assert.EndsWith("satır 19 " + new string('x', 40), File.ReadAllLines(dosya).Last());   // en yeni satır kaybolmaz
        }
        finally
        {
            File.Delete(dosya);
            File.Delete(gunluk.EskiYol);
        }
    }

    [Fact]
    public void DosyaGunlugu_YazilamazsaCokmez()
    {
        var gunluk = new DosyaGunlugu(Path.Combine(Path.GetTempPath(), "olmayan-klasor-" + Guid.NewGuid(), "x.log"));

        var hata = Record.Exception(() => gunluk.Yaz("Asistan", "deneme"));

        Assert.Null(hata);
    }

    // ================= Yeniden dene =================

    [Fact]
    public async Task YenidenDene_AnahtarSonradanTanimlandiysa_GeminiyeDoner()
    {
        string? ortamdakiAnahtar = null;
        var isleyici = Basarili();
        var gunluk = new BellekGunlugu();
        var servis = Servis(isleyici, anahtar: null, gunluk: gunluk, anahtarKaynagi: () => ortamdakiAnahtar);
        Assert.Equal(YapayZekaHataTuru.AnahtarYok, servis.SonNeden!.Tur);

        ortamdakiAnahtar = TestAnahtari;   // kullanıcı anahtarı tanımladı
        bool sonuc = await servis.YenidenDeneAsync(CancellationToken.None);

        Assert.True(sonuc);
        Assert.Equal("Gemini", servis.AktifKaynak);
        Assert.Null(servis.SonNeden);
        Assert.Single(isleyici.Istekler);
        Assert.Contains(gunluk.Satirlar, s => s.Contains("Gemini yeniden yanıt veriyor"));
    }

    [Fact]
    public async Task YenidenDene_HalaHataVarsa_YeniNedenleFalse()
    {
        var servis = Servis(Yanit(HttpStatusCode.Unauthorized));

        bool sonuc = await servis.YenidenDeneAsync(CancellationToken.None);

        Assert.False(sonuc);
        Assert.Equal("Çevrimdışı yedek", servis.AktifKaynak);
        Assert.Equal(YapayZekaHataTuru.GecersizAnahtar, servis.SonNeden!.Tur);
    }

    [Fact]
    public async Task YenidenDene_KotaBeklemesiniBeklemez()
    {
        bool kota = true;
        var isleyici = new SahteHttpIsleyici((istek, iptal) => kota
            ? Task.FromResult(SahteHttpIsleyici.Json("{}", HttpStatusCode.TooManyRequests))
            : Basarili().GonderAsync(istek, iptal));
        var servis = Servis(isleyici);

        await SorAsync(servis);
        kota = false;
        bool sonuc = await servis.YenidenDeneAsync(CancellationToken.None);   // 1 dakika dolmadan

        Assert.True(sonuc);
        Assert.Equal(2, isleyici.Istekler.Count);
    }

    [Fact]
    public async Task AsistanServisi_YenidenDene_GeminiDegilseFalse()
    {
        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), "TALIMAT");

        Assert.False(await asistan.YenidenDeneAsync());
        Assert.Null(asistan.YedekNedeni);
    }

    [Fact]
    public async Task AsistanServisi_YedekNedeniniGosterir()
    {
        var asistan = new AsistanServisi(Servis(Yanit(HttpStatusCode.TooManyRequests)), "TALIMAT");

        await asistan.SorAsync("Limit emri nedir?");

        Assert.Equal("429 kota", asistan.YedekNedeni!.KisaMetin);
    }
}
