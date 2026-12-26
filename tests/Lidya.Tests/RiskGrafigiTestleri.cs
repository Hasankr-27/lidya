using Lidya.Business.Portfoy;
using Lidya.Business.YapayZeka;
using Lidya.Domain.Enums;

namespace Lidya.Tests;

/// <summary>
/// Asistanın görsel risk cevabı: ağırlık, para birimi dağılımı ve en büyük pozisyon hesabı; grafikle metnin aynı
/// rakamları kullanması; çevrimdışı yedekte koddan özet; modelin rakam değiştirmesi ya da tavsiye vermesi. Ağa çıkılmaz.
/// </summary>
public class RiskGrafigiTestleri
{
    private const string RiskSorusu = "Portföyümde risk nerede yoğunlaşıyor?";

    /// <summary>
    /// PortfoyOzetiTestleri.OrnekPortfoy: THYAO 33.000 TRY, AAPL 18.000 TRY (45 USD × 40), nakit 50.000 → toplam 101.000 TRY.
    /// </summary>
    private static async Task<(PortfoyOzeti Ozet, PortfoyRiskDegerlendirmesi Degerlendirme)> OrnekAsync()
    {
        var (hesap, uretici, fiyatlar) = PortfoyOzetiTestleri.OrnekPortfoy();
        var ozet = await new PortfoyHesaplayici(fiyatlar, Ornek.Kur(40m)).HesaplaAsync(hesap);
        var baglam = PortfoyOzetiUreticisi.Hesapla(hesap, ozet, [], [], new Dictionary<string, decimal>());
        return (ozet, PortfoyOzetiUreticisi.RiskIleMetneCevir(baglam, RiskDagilimiHesaplayici.Hesapla(ozet)));
    }

    /// <summary>Hep aynı cevabı veren ve aldığı talimatı saklayan sahte model.</summary>
    private sealed class SabitCevapServisi(string cevap) : IYapayZekaServisi
    {
        public string AktifKaynak => GeminiServisi.Ad;
        public string? SonTalimat { get; private set; }

        public Task<string> CevapUretAsync(string sistemTalimati, List<SohbetMesaji> gecmis, string kullaniciMesaji, CancellationToken iptal)
        {
            SonTalimat = sistemTalimati;
            return Task.FromResult(cevap);
        }
    }

    // ================= Hesap =================

    [Fact]
    public async Task Hesapla_AgirlikParaBirimiVeEnBuyukPozisyon()
    {
        var (_, d) = await OrnekAsync();
        var r = d.Risk;

        Assert.Equal(101_000m, r.ToplamDeger);
        Assert.Equal(new[] { "THYAO", "AAPL" }, r.Pozisyonlar.Select(p => p.Sembol));   // büyükten küçüğe
        Assert.Equal(32.7m, r.Pozisyonlar[0].Agirlik);   // 33.000 / 101.000
        Assert.Equal(17.8m, r.Pozisyonlar[1].Agirlik);   // 18.000 / 101.000
        Assert.Equal(49.5m, r.NakitAgirligi);            // 50.000 / 101.000
        Assert.Equal(Piyasa.BIST, r.Pozisyonlar[0].Piyasa);
        Assert.Equal(Piyasa.ABD, r.Pozisyonlar[1].Piyasa);

        // TRY = THYAO + nakit = 83.000 → %82,2; USD = AAPL 18.000 → %17,8
        Assert.Equal(new[] { ParaBirimi.TRY, ParaBirimi.USD }, r.ParaBirimleri.Select(b => b.ParaBirimi));
        Assert.Equal(82.2m, r.ParaBirimleri[0].Agirlik);
        Assert.Equal(17.8m, r.ParaBirimleri[1].Agirlik);

        Assert.Equal("THYAO", r.EnBuyukPozisyon!.Sembol);
        Assert.Equal("%32,7", r.EnBuyukPozisyon.AgirlikMetni);
    }

    [Fact]
    public void Hesapla_PozisyonYoksa_TamamiNakit_UsdSifirOlarakGorunur()
    {
        var ozet = new PortfoyOzeti(ParaBirimi.TRY, 1_000m, [], 0m, 0m, 0m);

        var r = RiskDagilimiHesaplayici.Hesapla(ozet);

        Assert.Empty(r.Pozisyonlar);
        Assert.Null(r.EnBuyukPozisyon);
        Assert.Equal(100m, r.NakitAgirligi);
        Assert.Equal(100m, r.ParaBirimleri.Single(b => b.ParaBirimi == ParaBirimi.TRY).Agirlik);
        Assert.Equal(0m, r.ParaBirimleri.Single(b => b.ParaBirimi == ParaBirimi.USD).Agirlik);
    }

    [Fact]
    public void Hesapla_UsdHesapta_NakitUsdSayilir()
    {
        var ozet = new PortfoyOzeti(ParaBirimi.USD, 600m,
            [new PozisyonDegeri("THYAO", 10, 330m, ParaBirimi.TRY, 30m, 300m, 400m, 100m, 33.3m)], 300m, 400m, 100m);

        var r = RiskDagilimiHesaplayici.Hesapla(ozet);

        Assert.Equal(40m, r.ParaBirimleri.Single(b => b.ParaBirimi == ParaBirimi.TRY).Agirlik);   // 400 / 1.000
        Assert.Equal(60m, r.ParaBirimleri.Single(b => b.ParaBirimi == ParaBirimi.USD).Agirlik);   // nakit 600 / 1.000
    }

    // ================= Para birimi riski =================

    /// <summary>Hesap para biriminde değeri verilen tek pozisyon (fiyat/maliyet alanları bu hesapta kullanılmaz).</summary>
    private static PozisyonDegeri Poz(string sembol, ParaBirimi fiyatBirimi, decimal deger) =>
        new(sembol, 1, deger, fiyatBirimi, deger, deger, deger, 0m, 0m);

    private static PortfoyOzeti Ozet(ParaBirimi hesapBirimi, decimal nakit, params PozisyonDegeri[] pozisyonlar)
    {
        decimal pozDeger = pozisyonlar.Sum(p => p.GuncelDeger);
        return new PortfoyOzeti(hesapBirimi, nakit, [.. pozisyonlar], pozDeger, pozDeger, 0m);
    }

    private static decimal Pay(RiskDagilimi r, ParaBirimi birim) => r.ParaBirimleri.Single(b => b.ParaBirimi == birim).Agirlik;

    [Theory]
    [InlineData("USDTRY", ParaBirimi.USD)]
    [InlineData("EURTRY", ParaBirimi.EUR)]
    [InlineData("GBPTRY", ParaBirimi.GBP)]
    [InlineData("CHFTRY", ParaBirimi.CHF)]
    [InlineData("JPYTRY", ParaBirimi.JPY)]
    public void DovizCifti_IlkParaBirimineSayilir_TryyeDegil(string sembol, ParaBirimi beklenen)
    {
        var r = RiskDagilimiHesaplayici.Hesapla(Ozet(ParaBirimi.TRY, 0m, Poz(sembol, ParaBirimi.TRY, 1_000m)));

        Assert.Equal(beklenen, r.Pozisyonlar.Single().ParaBirimi);
        Assert.Equal(100m, Pay(r, beklenen));
        Assert.Equal(0m, Pay(r, ParaBirimi.TRY));   // fiyatı TL olsa da TL riski değildir
    }

    [Theory]
    [InlineData("AAPL")]
    [InlineData("MSFT")]
    [InlineData("NVDA")]
    [InlineData("TSLA")]
    [InlineData("AMZN")]
    public void AbdHissesi_UsdSayilir(string sembol)
    {
        var r = RiskDagilimiHesaplayici.Hesapla(Ozet(ParaBirimi.TRY, 0m, Poz(sembol, ParaBirimi.USD, 1_000m)));

        Assert.Equal(ParaBirimi.USD, r.Pozisyonlar.Single().ParaBirimi);
        Assert.Equal(100m, Pay(r, ParaBirimi.USD));
    }

    [Theory]
    [InlineData("THYAO")]
    [InlineData("GARAN")]
    [InlineData("ASELS")]
    [InlineData("EREGL")]
    [InlineData("BIMAS")]
    public void BistHissesi_TrySayilir(string sembol)
    {
        var r = RiskDagilimiHesaplayici.Hesapla(Ozet(ParaBirimi.TRY, 0m, Poz(sembol, ParaBirimi.TRY, 1_000m)));

        Assert.Equal(ParaBirimi.TRY, r.Pozisyonlar.Single().ParaBirimi);
        Assert.Equal(100m, Pay(r, ParaBirimi.TRY));
    }

    [Fact]
    public void UsdHesapta_UsdTryPozisyonu_VeNakit_UsdSayilir()
    {
        // USD hesabında USDTRY tutmak: nakit de pozisyon da USD riski.
        var r = RiskDagilimiHesaplayici.Hesapla(Ozet(ParaBirimi.USD, 300m, Poz("USDTRY", ParaBirimi.TRY, 700m)));

        Assert.Equal(100m, Pay(r, ParaBirimi.USD));
        Assert.Equal(0m, Pay(r, ParaBirimi.TRY));
    }

    [Fact]
    public void KarisikPortfoy_DovizlerAyriSayilir_BuyuktenKucugeSiralanir()
    {
        // Toplam 10.000 TRY: EURTRY 4.010, THYAO 1.994 + nakit 1.000 = TRY 2.994, AAPL 1.400 + USDTRY 1.120 = USD 2.520,
        // CHFTRY 272, GBPTRY 204. Eski (hatalı) hesap döviz çiftlerini TRY'ye sayıp TRY'yi %86,0 gösterirdi.
        var r = RiskDagilimiHesaplayici.Hesapla(Ozet(ParaBirimi.TRY, 1_000m,
            Poz("EURTRY", ParaBirimi.TRY, 4_010m),
            Poz("THYAO", ParaBirimi.TRY, 1_994m),
            Poz("AAPL", ParaBirimi.USD, 1_400m),
            Poz("USDTRY", ParaBirimi.TRY, 1_120m),
            Poz("CHFTRY", ParaBirimi.TRY, 272m),
            Poz("GBPTRY", ParaBirimi.TRY, 204m)));

        Assert.Equal(
            new[] { (ParaBirimi.EUR, 40.1m), (ParaBirimi.TRY, 29.9m), (ParaBirimi.USD, 25.2m), (ParaBirimi.CHF, 2.7m), (ParaBirimi.GBP, 2.0m) },
            r.ParaBirimleri.Select(b => (b.ParaBirimi, b.Agirlik)));
        Assert.Equal(10_000m, r.ParaBirimleri.Sum(b => b.Deger));   // hiçbir tutar kaybolmaz ya da iki kez sayılmaz

        Assert.Contains("EUR %40,1 | TRY %29,9 | USD %25,2 | CHF %2,7 | GBP %2,0", RiskDagilimiMetni.MetneCevir(r));
        Assert.Contains("EUR %40,1 · TRY %29,9 · USD %25,2 · CHF %2,7 · GBP %2,0", RiskDagilimiMetni.CevrimdisiOzet(r));
    }

    /// <summary>
    /// "uzun vadeli" simülasyonunun bileşimi (EURTRY, ASELS, AAPL, USDTRY, CHFTRY, GBPTRY, az nakit), sabit tutarlarla.
    /// Beklenen: EUR %40,6, TRY %29,2, USD %25,4, CHF %2,7, GBP %2,0.
    /// </summary>
    private static RiskDagilimi UzunVadeliPortfoy() => RiskDagilimiHesaplayici.Hesapla(Ozet(ParaBirimi.TRY, 5m,
        Poz("EURTRY", ParaBirimi.TRY, 4_060m),
        Poz("ASELS", ParaBirimi.TRY, 2_915m),
        Poz("AAPL", ParaBirimi.USD, 1_340m),
        Poz("USDTRY", ParaBirimi.TRY, 1_200m),
        Poz("CHFTRY", ParaBirimi.TRY, 270m),
        Poz("GBPTRY", ParaBirimi.TRY, 200m)));

    [Fact]
    public void UzunVadeliPortfoy_ParaBirimiDagilimi()
    {
        var r = UzunVadeliPortfoy();

        Assert.Equal(
            new[] { (ParaBirimi.EUR, 40.6m), (ParaBirimi.TRY, 29.2m), (ParaBirimi.USD, 25.4m), (ParaBirimi.CHF, 2.7m), (ParaBirimi.GBP, 2.0m) },
            r.ParaBirimleri.Select(b => (b.ParaBirimi, b.Agirlik)));
    }

    [Theory]
    [InlineData("En büyük para birimi payı EUR'da (%40,6); TRY %29,2, USD %25,4.", true)]   // düzeltilmiş rakamlar
    [InlineData("Portföyün %86,0'ı TRY cinsinden.", false)]                                // eski (hatalı) hesap
    public void UzunVadeliPortfoy_AsistanYorumuDuzeltilmisRakamlarlaAyni(string modelCevabi, bool aynenKalir)
    {
        var r = UzunVadeliPortfoy();
        var d = new PortfoyRiskDegerlendirmesi(RiskDagilimiMetni.MetneCevir(r), r);

        // Modele giden metin ve çevrimdışı özet grafikle aynı rakamları taşır.
        Assert.Contains("EUR %40,6 | TRY %29,2 | USD %25,4 | CHF %2,7 | GBP %2,0", d.Metin);
        Assert.Contains("EUR %40,6 · TRY %29,2 · USD %25,4 · CHF %2,7 · GBP %2,0", RiskDagilimiMetni.CevrimdisiOzet(r));

        // Model başka bir yüzde yazarsa (ör. eski hesabın TRY %86,0'ı) yorumu gösterilmez, koddan özet konur.
        var (cevap, kaynak) = AsistanServisi.RiskCevabiniDenetle(modelCevabi, GeminiServisi.Ad, d);
        Assert.Equal(aynenKalir, cevap == modelCevabi);
        if (!aynenKalir)
        {
            Assert.Equal(RiskDagilimiMetni.KodOzetiKaynagi, kaynak);
            Assert.Contains("EUR %40,6 · TRY %29,2", cevap);
        }
    }

    [Fact]
    public async Task Agirliklar_PortfoyOzetiyleBirebirAyni()
    {
        var (hesap, _, fiyatlar) = PortfoyOzetiTestleri.OrnekPortfoy();
        var ozet = await new PortfoyHesaplayici(fiyatlar, Ornek.Kur(40m)).HesaplaAsync(hesap);

        var baglam = PortfoyOzetiUreticisi.Hesapla(hesap, ozet, [], [], new Dictionary<string, decimal>());
        var risk = RiskDagilimiHesaplayici.Hesapla(ozet);

        Assert.Equal(baglam.Pozisyonlar.Select(p => (p.Sembol, p.Agirlik)), risk.Pozisyonlar.Select(p => (p.Sembol, p.Agirlik)));
        Assert.Equal(baglam.NakitOrani, risk.NakitAgirligi);
        Assert.Equal(baglam.EnBuyukPozisyon!.Agirlik, risk.EnBuyukPozisyon!.Agirlik);
    }

    // ================= Metin =================

    [Fact]
    public async Task Metin_GrafiktekiYuzdeleriAynenIcerir_TavsiyeYasagiYazilir()
    {
        var (_, d) = await OrnekAsync();

        Assert.Contains(PortfoyOzetiUreticisi.Baslik, d.Metin);
        Assert.Contains(RiskDagilimiMetni.Baslik, d.Metin);
        Assert.Contains("Pozisyon ağırlıkları: THYAO %32,7 | AAPL %17,8 | Nakit %49,5", d.Metin);
        Assert.Contains("TRY %82,2 | USD %17,8", d.Metin);
        Assert.Contains("En büyük pozisyon: THYAO, portföydeki payı %32,7.", d.Metin);
        Assert.Contains("önerme", d.Metin);
    }

    [Fact]
    public async Task CevrimdisiOzet_YalnizcaVerilenYuzdeleriKullanir()
    {
        var (_, d) = await OrnekAsync();

        string ozet = RiskDagilimiMetni.CevrimdisiOzet(d.Risk);

        Assert.Contains("En büyük pozisyon: THYAO, portföydeki payı %32,7.", ozet);
        Assert.Contains("TRY %82,2 · USD %17,8", ozet);
        Assert.True(RiskDagilimiMetni.YuzdelerUyumluMu(ozet, d.Metin));
        Assert.False(RiskDagilimiMetni.TavsiyeIceriyorMu(ozet));
    }

    [Theory]
    [InlineData("Ağırlık THYAO'da toplanıyor (%32,7); nakit payı %49,5.", true)]
    [InlineData("USD payı 17,8% düzeyinde, yüzde 82,2 TRY.", true)]
    [InlineData("THYAO portföyün %33'ü.", false)]           // yuvarlanmış: grafikteki %32,7 ile aynı değil
    [InlineData("Hisselerin toplamı %50,5.", false)]         // modelin kendi hesabı
    [InlineData("Yüzde yok, yalnızca yorum.", true)]
    public async Task YuzdelerUyumluMu_YalnizcaVerilenYuzdelereIzinVerir(string cevap, bool beklenen)
    {
        var (_, d) = await OrnekAsync();
        Assert.Equal(beklenen, RiskDagilimiMetni.YuzdelerUyumluMu(cevap, d.Metin));
    }

    [Theory]
    [InlineData("THYAO'daki payını azaltmalısın.", true)]
    [InlineData("Portföyü çeşitlendirmelisiniz.", true)]
    [InlineData("Dolar payını artırmayı öneririm.", true)]
    [InlineData("Nakit oranını düşürmeyi düşünebilirsin.", true)]
    [InlineData("Ağırlık THYAO'da yoğunlaşıyor; USD payı daha küçük.", false)]
    [InlineData("Portföyün yarısı nakitte duruyor.", false)]
    public void TavsiyeIceriyorMu(string cevap, bool beklenen)
    {
        Assert.Equal(beklenen, RiskDagilimiMetni.TavsiyeIceriyorMu(cevap));
    }

    // ================= Niyet =================

    [Theory]
    [InlineData(RiskSorusu, true)]
    [InlineData("Portföyüm nerede yoğunlaşıyor?", true)]
    [InlineData("Portföyüm yeterince çeşitli mi?", true)]
    [InlineData("Nakit oranım ne?", false)]
    [InlineData("Limit emri nedir?", false)]
    [InlineData("AAPL riskli mi?", false)]   // tek varlık sorusu: portföy grafiği gösterilmez
    public void RiskSorusuMu(string soru, bool beklenen)
    {
        Assert.Equal(beklenen, NiyetSiniflandirici.RiskSorusuMu(soru));
    }

    // ================= Asistan akışı =================

    [Fact]
    public async Task Gemini_UyumluCevap_AynenKalir_GrafikVerisiEklenir()
    {
        var (_, d) = await OrnekAsync();
        const string yorum = "Ağırlık THYAO'da toplanıyor (%32,7); portföyün %49,5'i nakit, USD payı %17,8.";
        var servis = new SabitCevapServisi(yorum);
        var asistan = new AsistanServisi(servis, "TALIMAT", riskKaynagi: _ => Task.FromResult<PortfoyRiskDegerlendirmesi?>(d));

        var cevap = await asistan.SorAsync(RiskSorusu);

        Assert.Equal(yorum, cevap.Metin);
        Assert.Equal(GeminiServisi.Ad, cevap.Kaynak);
        Assert.Same(d.Risk, cevap.Risk);   // grafik, modele gönderilenle aynı nesneden çizilir
        Assert.True(cevap.PortfoyVerisiKullanildi);
        Assert.Contains(d.Metin, servis.SonTalimat);
    }

    [Theory]
    [InlineData("THYAO portföyün yaklaşık %33'ü.")]
    [InlineData("THYAO payı %32,7; bu payı azaltmalısın.")]
    public async Task Gemini_RakamDegistirirseYaDaTavsiyeVerirse_KoddanOzetGosterilir(string modelCevabi)
    {
        var (_, d) = await OrnekAsync();
        var asistan = new AsistanServisi(new SabitCevapServisi(modelCevabi), "TALIMAT",
            riskKaynagi: _ => Task.FromResult<PortfoyRiskDegerlendirmesi?>(d));

        var cevap = await asistan.SorAsync(RiskSorusu);

        Assert.StartsWith(AsistanServisi.RiskCevabiDegistirildiNotu, cevap.Metin);
        Assert.Equal(RiskDagilimiMetni.KodOzetiKaynagi, cevap.Kaynak);
        Assert.NotNull(cevap.Risk);   // grafik yine görünür
    }

    [Fact]
    public async Task CevrimdisiYedek_GrafikYineGorunur_YanindaCevrimdisiOzet()
    {
        var (_, d) = await OrnekAsync();
        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), SistemTalimati.Olustur(0.001m),
            riskKaynagi: _ => Task.FromResult<PortfoyRiskDegerlendirmesi?>(d));

        var cevap = await asistan.SorAsync(RiskSorusu);

        Assert.Equal(RiskDagilimiMetni.CevrimdisiOzet(d.Risk), cevap.Metin);
        Assert.Equal(SahteYapayZekaServisi.Ad, cevap.Kaynak);
        Assert.Same(d.Risk, cevap.Risk);
    }

    [Fact]
    public async Task RiskOlmayanPortfoySorusu_RiskKaynagiCagrilmaz_GrafikYok()
    {
        int riskCagrisi = 0;
        var asistan = new AsistanServisi(new SabitCevapServisi("tamam"), "TALIMAT",
            portfoyOzetiKaynagi: _ => Task.FromResult<string?>(PortfoyOzetiUreticisi.Baslik),
            riskKaynagi: _ => { riskCagrisi++; return Task.FromResult<PortfoyRiskDegerlendirmesi?>(null); });

        var cevap = await asistan.SorAsync("Nakit oranım ne?");

        Assert.Equal(0, riskCagrisi);
        Assert.Null(cevap.Risk);
    }

    [Fact]
    public async Task RiskAlinamazsa_GrafikYok_SayiVerilmezNotuEklenir()
    {
        var servis = new SabitCevapServisi("Verilere ulaşılamadı.");
        var asistan = new AsistanServisi(servis, "TALIMAT",
            riskKaynagi: _ => throw new InvalidOperationException("veritabanı kilitli"));

        var cevap = await asistan.SorAsync(RiskSorusu);

        Assert.Null(cevap.Risk);
        Assert.False(cevap.PortfoyVerisiKullanildi);
        Assert.Contains(AsistanServisi.OzetYokNotu, servis.SonTalimat);
        Assert.Contains("veritabanı kilitli", asistan.SonOzetHatasi);
    }
}
