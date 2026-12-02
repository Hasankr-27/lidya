using System.Text.Json;
using PortfolioSim.Business.YapayZeka;

namespace PortfolioSim.Tests;

/// <summary>
/// Asistanın portföy bağlamı: niyet ayrımı, özetin yalnızca portföy sorusunda eklenmesi,
/// özet alınamazsa sohbetin sürmesi ve çevrimdışı yedekle uçtan uca akış. İnternete çıkılmaz.
/// </summary>
public class PortfoyAsistaniTestleri
{
    private const string Talimat = "TALIMAT";

    /// <summary>Kendisine gönderilen sistem talimatlarını kaydeden sahte servis.</summary>
    private sealed class KaydedenServis : IYapayZekaServisi
    {
        public string AktifKaynak => "Kaydeden";
        public List<string> Talimatlar { get; } = new();

        public Task<string> CevapUretAsync(string sistemTalimati, List<SohbetMesaji> gecmis, string kullaniciMesaji, CancellationToken iptal)
        {
            Talimatlar.Add(sistemTalimati);
            return Task.FromResult("tamam");
        }
    }

    /// <summary>Kaç kez çağrıldığını sayan özet kaynağı.</summary>
    private sealed class SayanKaynak(string? ozet)
    {
        public int Cagri { get; private set; }

        public Task<string?> AlAsync(CancellationToken _)
        {
            Cagri++;
            return Task.FromResult(ozet);
        }
    }

    private const string OrnekOzet = PortfoyOzetiUreticisi.Baslik + " (aktif simülasyon: \"Test\")\nNakit: 100,00 TRY";

    // ================= Niyet ayrımı =================

    [Theory]
    [InlineData("Portföyümde risk nerede yoğunlaşıyor?")]
    [InlineData("En çok nerede zarardayım?")]
    [InlineData("Nakit oranım ne?")]
    [InlineData("Bekleyen emirlerim ne durumda?")]
    [InlineData("Bakiyem ne kadar?")]
    [InlineData("THYAO'dan kaç adet var?")]
    [InlineData("Şu an kârda mıyım?")]
    [InlineData("Pozisyonlarımı özetler misin?")]
    [InlineData("Emrim gerçekleşti mi?")]
    public void Niyet_PortfoySorusunuYakalar(string soru)
    {
        Assert.Equal(SoruNiyeti.Portfoy, NiyetSiniflandirici.Siniflandir(soru));
    }

    [Theory]
    [InlineData("Limit emri nedir?")]
    [InlineData("Stop emri ne işe yarar?")]
    [InlineData("Komisyon nasıl hesaplanıyor?")]
    [InlineData("Piyasa emri nedir?")]
    [InlineData("Enflasyon nedir?")]
    [InlineData("Faiz kararı piyasaları nasıl etkiler?")]   // "karar" kâr sayılmaz
    [InlineData("Döviz kuru neye karşı ölçülür?")]          // "karşı" kâr sayılmaz
    [InlineData("")]
    public void Niyet_GenelSoruyuPortfoySanmaz(string soru)
    {
        Assert.Equal(SoruNiyeti.GenelBilgi, NiyetSiniflandirici.Siniflandir(soru));
    }

    // ================= Bağlam ekleme =================

    [Fact]
    public async Task GenelSoru_OzetEklenmez_KaynakHicCagrilmaz()
    {
        var servis = new KaydedenServis();
        var kaynak = new SayanKaynak(OrnekOzet);
        var asistan = new AsistanServisi(servis, Talimat, kaynak.AlAsync);

        var cevap = await asistan.SorAsync("Limit emri nedir?");

        Assert.Equal(Talimat, servis.Talimatlar.Single());   // talimat aynen gitti
        Assert.Equal(0, kaynak.Cagri);                         // veritabanına/fiyata hiç gidilmedi
        Assert.False(cevap.PortfoyVerisiKullanildi);
        Assert.Equal(SoruNiyeti.GenelBilgi, asistan.SonNiyet);
    }

    [Fact]
    public async Task PortfoySorusu_OzetTalimatinSonunaEklenir()
    {
        var servis = new KaydedenServis();
        var kaynak = new SayanKaynak(OrnekOzet);
        var asistan = new AsistanServisi(servis, Talimat, kaynak.AlAsync);

        var cevap = await asistan.SorAsync("Nakit oranım ne?");

        Assert.Equal(Talimat + Environment.NewLine + Environment.NewLine + OrnekOzet, servis.Talimatlar.Single());
        Assert.Equal(1, kaynak.Cagri);
        Assert.True(cevap.PortfoyVerisiKullanildi);
        Assert.Null(asistan.SonOzetHatasi);
    }

    [Fact]
    public async Task OzetKaynagiYoksa_PortfoySorusundaDaTalimatDegismez()
    {
        var servis = new KaydedenServis();

        await new AsistanServisi(servis, Talimat).SorAsync("Nakit oranım ne?");

        Assert.Equal(Talimat, servis.Talimatlar.Single());
    }

    [Fact]
    public async Task AktifSimulasyonYoksa_SayiUydurmaNotuEklenir()
    {
        var servis = new KaydedenServis();
        var asistan = new AsistanServisi(servis, Talimat, new SayanKaynak(null).AlAsync);

        var cevap = await asistan.SorAsync("Bakiyem ne kadar?");

        Assert.EndsWith(AsistanServisi.OzetYokNotu, servis.Talimatlar.Single());
        Assert.False(cevap.PortfoyVerisiKullanildi);
        Assert.Equal("Aktif simülasyon yok", asistan.SonOzetHatasi);
    }

    [Fact]
    public async Task OzetAlinirkenHataOlursa_SohbetDurmaz()
    {
        var servis = new KaydedenServis();
        var asistan = new AsistanServisi(servis, Talimat, _ => throw new InvalidOperationException("veritabanı meşgul"));

        var cevap = await asistan.SorAsync("Pozisyonlarım ne durumda?");

        Assert.Equal("tamam", cevap.Metin);
        Assert.EndsWith(AsistanServisi.OzetYokNotu, servis.Talimatlar.Single());
        Assert.Equal("veritabanı meşgul", asistan.SonOzetHatasi);
    }

    [Fact]
    public void SistemTalimati_PortfoyKuraliniIcerir()
    {
        string talimat = SistemTalimati.Olustur(0.001m);

        Assert.Contains("cevaplarını YALNIZCA bu özete dayandır", talimat);
        Assert.Contains("Özette olmayan bir sayı uydurma", talimat);
        Assert.Contains("hangi varlığın alınıp satılacağına dair tavsiye veremezsin", talimat);
    }

    // ================= Uçtan uca: çevrimdışı yedek =================

    [Fact]
    public async Task UctanUca_SahteServis_PortfoySorusundaGercekOzetiGosterir_GenelSorudaGostermez()
    {
        var (hesap, uretici, _) = PortfoyOzetiTestleri.OrnekPortfoy();
        int ozetCagrisi = 0;
        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), SistemTalimati.Olustur(0.001m), async _ =>
        {
            ozetCagrisi++;
            return PortfoyOzetiUreticisi.MetneCevir(await uretici.HesaplaAsync(hesap, [], []));
        });

        var portfoy = await asistan.SorAsync("Portföyümde risk nerede yoğunlaşıyor?");

        Assert.True(portfoy.PortfoyVerisiKullanildi);
        Assert.Equal("Çevrimdışı yedek", portfoy.Kaynak);
        Assert.Contains("Yoğunlaşma: en büyük pozisyon THYAO, portföydeki payı %32,7.", portfoy.Metin);
        Assert.Contains("Piyasa dağılımı: ABD %17,8 | BIST %32,7 | Döviz %0,0 | Nakit %49,5", portfoy.Metin);
        Assert.DoesNotContain("ASLA alım satım", portfoy.Metin);   // talimatın kuralları kullanıcıya gösterilmez

        var genel = await asistan.SorAsync("Limit emri nedir?");

        Assert.False(genel.PortfoyVerisiKullanildi);
        Assert.DoesNotContain(PortfoyOzetiUreticisi.Baslik, genel.Metin);
        Assert.Contains("limit fiyatına", genel.Metin);
        Assert.Equal(1, ozetCagrisi);
        Assert.Equal(4, asistan.Gecmis.Count);
    }

    [Fact]
    public async Task UctanUca_SahteServis_OzetVarkenDeTavsiyeVermez()
    {
        var (hesap, uretici, _) = PortfoyOzetiTestleri.OrnekPortfoy();
        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), SistemTalimati.Olustur(0.001m),
            async _ => PortfoyOzetiUreticisi.MetneCevir(await uretici.HesaplaAsync(hesap, [], [])));

        var cevap = await asistan.SorAsync("Portföyümdeki THYAO'yu satmalı mıyım?");

        Assert.StartsWith("Alım-satım tavsiyesi veremem", cevap.Metin);
    }

    [Fact]
    public async Task UctanUca_SahteServis_OzetAlinamazsaSayiVermez()
    {
        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), SistemTalimati.Olustur(0.001m), _ => Task.FromResult<string?>(null));

        var cevap = await asistan.SorAsync("Nakit oranım ne?");

        Assert.StartsWith("Portföy verilerine şu an ulaşamıyorum", cevap.Metin);
    }

    // ================= Uçtan uca: Gemini isteğinin içeriği =================

    [Fact]
    public async Task Gemini_OzetYalnizcaPortfoySorusundaIstegeGirer()
    {
        var govdeler = new List<string>();
        var isleyici = new SahteHttpIsleyici(async (istek, iptal) =>
        {
            govdeler.Add(await istek.Content!.ReadAsStringAsync(iptal));
            return SahteHttpIsleyici.Json("""{"candidates":[{"content":{"parts":[{"text":"cevap"}]}}]}""");
        });
        var gemini = new GeminiServisi(new HttpClient(isleyici), "test-anahtari",
            new GeminiAyarlari(new Uri("https://ornek.test/v1beta/"), "test-model", TimeSpan.FromSeconds(20)));
        var asistan = new AsistanServisi(gemini, "TALIMAT", _ => Task.FromResult<string?>(OrnekOzet));

        await asistan.SorAsync("Limit emri nedir?");
        await asistan.SorAsync("Nakit oranım ne?");

        string SistemMetni(string govde) => JsonDocument.Parse(govde).RootElement
            .GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString()!;
        Assert.Equal("TALIMAT", SistemMetni(govdeler[0]));
        Assert.Contains(PortfoyOzetiUreticisi.Baslik, SistemMetni(govdeler[1]));
        Assert.DoesNotContain(PortfoyOzetiUreticisi.Baslik, govdeler[1].Split("contents")[1]);   // özet sohbet geçmişine değil, sistem bağlamına
    }
}
