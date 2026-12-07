using PortfolioSim.Business.YapayZeka;

namespace PortfolioSim.Tests;

/// <summary>
/// Tavsiye/değerlendirme sorularında varlık özetinin bağlama eklenmesi: niyet ayrımı, sembol bulma,
/// en fazla iki varlık, adet okuma ve özet alınamazsa "ulaşılamadı" notu. İnternete çıkılmaz.
/// </summary>
public class VarlikAsistaniTestleri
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

    /// <summary>Hangi isteklerle çağrıldığını kaydeden varlık özeti kaynağı.</summary>
    private sealed class KaydedenKaynak
    {
        public List<VarlikOzetiIstegi> Istekler { get; } = new();

        public Task<VarlikDegerlendirmesi?> AlAsync(VarlikOzetiIstegi istek, CancellationToken _)
        {
            Istekler.Add(istek);
            return Task.FromResult<VarlikDegerlendirmesi?>(new(istek.Sembol, $"{VarlikOzetiUreticisi.Baslik}: {istek.Sembol} — örnek"));
        }
    }

    // ================= Niyet ve sembol bulma =================

    [Theory]
    [InlineData("AAPL almamı önerir misin", "AAPL")]
    [InlineData("Apple alayım mı?", "AAPL")]
    [InlineData("aapl'ı almalı mıyım?", "AAPL")]
    [InlineData("THYAO nasıl?", "THYAO")]
    [InlineData("Doları alsam mı?", "USDTRY")]
    [InlineData("Garanti iyi mi?", "GARAN")]
    [InlineData("Elimdeki TSLA'yı satayım mı?", "TSLA")]
    public void Niyet_TavsiyeVeSembol_VarlikNiyeti(string soru, string sembol)
    {
        Assert.Equal(SoruNiyeti.Varlik, NiyetSiniflandirici.Siniflandir(soru));
        Assert.Equal(sembol, NiyetSiniflandirici.SembolleriBul(soru)[0]);
    }

    [Theory]
    [InlineData("Limit emri nedir?")]                     // sembol yok
    [InlineData("Yeni simülasyon nasıl açılır?")]         // "yeni" Japon yeni değil
    [InlineData("AAPL kaç adet var?")]                    // sembol var ama tavsiye/değerlendirme yok
    [InlineData("Aldığım NVDA ne zamandı?")]              // geçmiş zaman: portföy sorusu
    public void Niyet_TavsiyeOlmayanSoru_VarlikNiyetiDegil(string soru)
    {
        Assert.NotEqual(SoruNiyeti.Varlik, NiyetSiniflandirici.Siniflandir(soru));
    }

    [Fact]
    public void SembolleriBul_MesajdakiSirayla_Tekrarsiz()
    {
        var semboller = NiyetSiniflandirici.SembolleriBul("Garanti mi THYAO mu, yoksa Apple mı? GARAN'ı tekrar soruyorum");

        Assert.Equal(new[] { "GARAN", "THYAO", "AAPL" }, semboller);
    }

    [Theory]
    [InlineData("10 adet AAPL alsam mı?", 10)]
    [InlineData("2,5 lot THYAO almalı mıyım", 2.5)]
    [InlineData("3 tane MSFT alayım mı", 3)]
    public void AdetBul_YazilanMiktariOkur(string soru, decimal adet)
    {
        Assert.Equal(adet, NiyetSiniflandirici.AdetBul(soru));
    }

    [Fact]
    public void AdetBul_MiktarYoksa_Null()
    {
        Assert.Null(NiyetSiniflandirici.AdetBul("AAPL almamı önerir misin"));
    }

    // ================= Bağlama ekleme =================

    [Fact]
    public async Task TavsiyeSorusu_VarlikOzetiniTalimataEkler()
    {
        var servis = new KaydedenServis();
        var kaynak = new KaydedenKaynak();
        var asistan = new AsistanServisi(servis, Talimat, varlikOzetiKaynagi: kaynak.AlAsync);

        var cevap = await asistan.SorAsync("AAPL almamı önerir misin");

        var istek = Assert.Single(kaynak.Istekler);
        Assert.Equal(new VarlikOzetiIstegi("AAPL", null), istek);
        Assert.Equal(Talimat + Environment.NewLine + Environment.NewLine + VarlikOzetiUreticisi.Baslik + ": AAPL — örnek",
            servis.Talimatlar.Single());
        Assert.Equal(SoruNiyeti.Varlik, asistan.SonNiyet);
        Assert.Equal(new[] { "AAPL" }, cevap.Varliklar);
    }

    [Fact]
    public async Task UcVarlikGecerse_YalnizcaIlkIkisiEklenir_AdetAktarilir()
    {
        var servis = new KaydedenServis();
        var kaynak = new KaydedenKaynak();
        var asistan = new AsistanServisi(servis, Talimat, varlikOzetiKaynagi: kaynak.AlAsync);

        await asistan.SorAsync("5 adet THYAO mu GARAN mı ASELS mi alayım?");

        Assert.Equal(new[] { new VarlikOzetiIstegi("THYAO", 5m), new VarlikOzetiIstegi("GARAN", 5m) }, kaynak.Istekler);
        Assert.DoesNotContain("ASELS", servis.Talimatlar.Single());
    }

    [Fact]
    public async Task GenelSoru_VarlikKaynagiCagrilmaz()
    {
        var servis = new KaydedenServis();
        var kaynak = new KaydedenKaynak();
        var asistan = new AsistanServisi(servis, Talimat, varlikOzetiKaynagi: kaynak.AlAsync);

        await asistan.SorAsync("Limit emri nedir?");
        await asistan.SorAsync("AAPL hangi borsada işlem görür?");   // sembol var ama değerlendirme yok

        Assert.Empty(kaynak.Istekler);
        Assert.All(servis.Talimatlar, t => Assert.Equal(Talimat, t));
    }

    [Fact]
    public async Task VarlikOzetiAlinamazsa_UlasilamadiNotuEklenir_SohbetDurmaz()
    {
        var servis = new KaydedenServis();
        var asistan = new AsistanServisi(servis, Talimat,
            varlikOzetiKaynagi: (_, _) => throw new InvalidOperationException("veritabanı meşgul"));

        var cevap = await asistan.SorAsync("AAPL alayım mı?");

        Assert.Equal("tamam", cevap.Metin);
        Assert.EndsWith(AsistanServisi.VarlikOzetYokNotu("AAPL"), servis.Talimatlar.Single());
        Assert.Equal("AAPL: veritabanı meşgul", asistan.SonOzetHatasi);
        Assert.Empty(cevap.Varliklar!);
    }

    [Fact]
    public async Task DurumBildirimi_OnceVerilerSonraYaziyor_GenelSorudaYalnizcaYaziyor()
    {
        var asistan = new AsistanServisi(new KaydedenServis(), Talimat, varlikOzetiKaynagi: new KaydedenKaynak().AlAsync);
        var durumlar = new List<string>();
        var ilerleme = new AnindaIlerleme(durumlar.Add);

        await asistan.SorAsync("AAPL alayım mı?", durum: ilerleme);
        await asistan.SorAsync("Limit emri nedir?", durum: ilerleme);

        Assert.Equal(new[] { AsistanServisi.DurumVerilerGetiriliyor, AsistanServisi.DurumYaziyor, AsistanServisi.DurumYaziyor }, durumlar);
    }

    [Fact]
    public async Task VarlikDegerlendir_DugmeSorusu_OzetiTetikler()
    {
        var kaynak = new KaydedenKaynak();
        var asistan = new AsistanServisi(new KaydedenServis(), Talimat, varlikOzetiKaynagi: kaynak.AlAsync);

        await asistan.VarlikDegerlendirAsync("msft");

        Assert.Equal("MSFT", Assert.Single(kaynak.Istekler).Sembol);
        Assert.Equal(AsistanServisi.DegerlendirmeSorusu("MSFT"), asistan.Gecmis[0].Metin);
    }

    [Fact]
    public async Task UctanUca_SahteServis_TavsiyeSorusundaTekCumleVeVarlikVerisi()
    {
        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), SistemTalimati.Olustur(0.001m),
            varlikOzetiKaynagi: new KaydedenKaynak().AlAsync);

        var cevap = await asistan.SorAsync("AAPL almamı önerir misin");

        Assert.StartsWith(SahteYapayZekaServisi.TavsiyeCumlesi, cevap.Metin);
        Assert.Contains(VarlikOzetiUreticisi.Baslik + ": AAPL", cevap.Metin);
        Assert.DoesNotContain("ASLA", cevap.Metin);
    }

    /// <summary>Progress&lt;T&gt; bildirimi başka iş parçacığına atar; test sırayı görebilsin diye anında çağıran sürüm.</summary>
    private sealed class AnindaIlerleme(Action<string> eylem) : IProgress<string>
    {
        public void Report(string deger) => eylem(deger);
    }
}
