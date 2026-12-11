using System.Net;
using System.Text;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>TCMB kur servisini sahte HTTP yanıtlarıyla test eder; gerçek TCMB'ye istek atılmaz.</summary>
public class TcmbKurServisiTestleri
{
    private static readonly DateTimeOffset Cuma = new(2026, 11, 27, 13, 0, 0, TimeSpan.Zero);   // 16:00 TSİ

    /// <summary>TCMB today.xml'inin kısaltılmış gerçek biçimi. JPY 100 birim üzerinden kote edilir.</summary>
    public static string OrnekXml(string tarih = "27.11.2026", string usdSatis = "50.7220", string jpyUnit = "100") => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <?xml-stylesheet type="text/xsl" href="isokur.xsl"?>
        <Tarih_Date Tarih="{tarih}" Date="11/27/2026" Bulten_No="2026/225">
          <Currency CrossOrder="0" Kod="USD" CurrencyCode="USD">
            <Unit>1</Unit><Isim>ABD DOLARI</Isim><CurrencyName>US DOLLAR</CurrencyName>
            <ForexBuying>50.6310</ForexBuying><ForexSelling>{usdSatis}</ForexSelling>
            <BanknoteBuying>50.5956</BanknoteBuying><BanknoteSelling>50.7981</BanknoteSelling>
            <CrossRateUSD/><CrossRateOther/>
          </Currency>
          <Currency CrossOrder="9" Kod="EUR" CurrencyCode="EUR">
            <Unit>1</Unit><Isim>EURO</Isim><CurrencyName>EURO</CurrencyName>
            <ForexBuying>55.4560</ForexBuying><ForexSelling>55.5559</ForexSelling>
            <BanknoteBuying>55.4172</BanknoteBuying><BanknoteSelling>55.6393</BanknoteSelling>
          </Currency>
          <Currency CrossOrder="10" Kod="GBP" CurrencyCode="GBP">
            <Unit>1</Unit><Isim>İNGİLİZ STERLİNİ</Isim><CurrencyName>POUND STERLING</CurrencyName>
            <ForexBuying>66.2400</ForexBuying><ForexSelling>66.5853</ForexSelling>
            <BanknoteBuying>66.1937</BanknoteBuying><BanknoteSelling>66.6852</BanknoteSelling>
          </Currency>
          <Currency CrossOrder="5" Kod="CHF" CurrencyCode="CHF">
            <Unit>1</Unit><Isim>İSVİÇRE FRANGI</Isim><CurrencyName>SWISS FRANK</CurrencyName>
            <ForexBuying>60.6800</ForexBuying><ForexSelling>60.7800</ForexSelling>
            <BanknoteBuying>60.6000</BanknoteBuying><BanknoteSelling>60.9000</BanknoteSelling>
          </Currency>
          <Currency CrossOrder="12" Kod="JPY" CurrencyCode="JPY">
            <Unit>{jpyUnit}</Unit><Isim>JAPON YENİ</Isim><CurrencyName>JAPENESE YEN</CurrencyName>
            <ForexBuying>32.3529</ForexBuying><ForexSelling>32.5672</ForexSelling>
            <BanknoteBuying>32.2397</BanknoteBuying><BanknoteSelling>32.7863</BanknoteSelling>
          </Currency>
        </Tarih_Date>
        """;

    public static SahteHttpIsleyici BasariliTcmb(string? xml = null) =>
        new((_, _) => Task.FromResult(Xml(xml ?? OrnekXml())));

    public static HttpResponseMessage Xml(string govde, HttpStatusCode kod = HttpStatusCode.OK) =>
        new(kod) { Content = new StringContent(govde, Encoding.UTF8, "text/xml") };

    private static TcmbKurServisi Servis(SahteHttpIsleyici isleyici, TimeProvider? zaman = null,
        IKurOnbellegi? onbellek = null, TimeSpan? zamanAsimi = null) =>
        new(new HttpClient(isleyici), onbellek, zaman ?? new SabitZaman(Cuma), zamanAsimi: zamanAsimi);

    [Fact]
    public async Task DogruXml_ForexSellingOkunur_TekIstekAtilir()
    {
        var isleyici = BasariliTcmb();
        var servis = Servis(isleyici);

        var kurlar = await servis.KurlariGetirAsync();

        Assert.Equal(50.7220m, kurlar.TlKarsiliklari[ParaBirimi.USD]);   // ForexSelling, ForexBuying değil
        Assert.Equal(55.5559m, kurlar.TlKarsiliklari[ParaBirimi.EUR]);
        Assert.Equal(66.5853m, kurlar.TlKarsiliklari[ParaBirimi.GBP]);
        Assert.Equal(60.7800m, kurlar.TlKarsiliklari[ParaBirimi.CHF]);
        Assert.Equal(new DateOnly(2026, 11, 27), kurlar.KurTarihi);
        Assert.Equal(TcmbKurServisi.Ad, kurlar.Kaynak);
        var istek = Assert.Single(isleyici.Istekler);
        Assert.Equal("https://www.tcmb.gov.tr/kurlar/today.xml", istek.AbsoluteUri);

        Assert.Equal(507.22m, servis.Cevir(10m, ParaBirimi.USD, ParaBirimi.TRY));
    }

    [Fact]
    public async Task Unit100OlanJpy_YuzeBolunur()
    {
        var kurlar = await Servis(BasariliTcmb()).KurlariGetirAsync();

        // XML: 100 JPY = 32,5672 TL → 1 JPY = 0,325672 TL (bölmeseydik 100 kat yanlış olurdu)
        Assert.Equal(0.325672m, kurlar.TlKarsiliklari[ParaBirimi.JPY]);
    }

    [Fact]
    public async Task Unit1OlanJpy_OlduguGibiKullanilir()
    {
        var kurlar = await Servis(BasariliTcmb(OrnekXml(jpyUnit: "1"))).KurlariGetirAsync();

        Assert.Equal(32.5672m, kurlar.TlKarsiliklari[ParaBirimi.JPY]);
    }

    [Fact]
    public async Task DovizFiyatSaglayici_TcmbKurundanBaslar_KaynakAdiTcmb()
    {
        var piyasa = new SimuleFiyatSaglayici(seed: 1);
        var doviz = new DovizFiyatSaglayici(Servis(BasariliTcmb()), piyasa);
        var jpyTry = new Varlik("JPYTRY", "Japon Yeni / Türk Lirası", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY);

        Assert.Equal(0.325672m, await doviz.GuncelFiyatAlAsync(jpyTry));
        Assert.Equal("TCMB + simüle gün içi hareket", doviz.KaynakAdi);
    }

    [Theory]
    [InlineData("<html><body>Bakım çalışması</body></html")]   // kapanmamış etiket
    [InlineData("")]
    public async Task BozukXml_KurBulunamadiException(string govde)
    {
        var hata = await Assert.ThrowsAsync<KurBulunamadiException>(() => Servis(BasariliTcmb(govde)).KurlariGetirAsync());
        Assert.Contains("XML", hata.Message);
    }

    [Fact]
    public async Task GecerliXmlAmaBeklenmeyenBicim_KurBulunamadiException()
    {
        // XML sağlam ama USD kuru boş: kabul edilmemeli.
        await Assert.ThrowsAsync<KurBulunamadiException>(() => Servis(BasariliTcmb(OrnekXml(usdSatis: ""))).KurlariGetirAsync());
        // Kökte tarih yok.
        await Assert.ThrowsAsync<KurBulunamadiException>(() => Servis(BasariliTcmb("<Tarih_Date></Tarih_Date>")).KurlariGetirAsync());
    }

    [Fact]
    public async Task ZamanAsimi_KurBulunamadiException()
    {
        var isleyici = new SahteHttpIsleyici(async (_, iptal) =>
        {
            await Task.Delay(Timeout.Infinite, iptal);
            return Xml("");
        });

        var hata = await Assert.ThrowsAsync<KurBulunamadiException>(() =>
            Servis(isleyici, zamanAsimi: TimeSpan.FromMilliseconds(100)).KurlariGetirAsync());
        Assert.Contains("yanıt vermedi", hata.Message);
    }

    [Fact]
    public async Task Sunucu404_KurBulunamadiException()
    {
        // Tatil günlerinde today.xml gelmeyebilir.
        var isleyici = new SahteHttpIsleyici((_, _) => Task.FromResult(Xml("", HttpStatusCode.NotFound)));

        var hata = await Assert.ThrowsAsync<KurBulunamadiException>(() => Servis(isleyici).KurlariGetirAsync());
        Assert.Contains("404", hata.Message);
    }

    [Fact]
    public async Task AsiriBuyukYanit_BellegeAlinmaz_KurBulunamadiOlur()
    {
        // 5 MB sınırını aşan gövde: HttpClient okumayı keser, servis bunu bağlantı hatası olarak raporlar.
        string dev = OrnekXml() + new string(' ', (int)HttpIstemcisi.EnBuyukYanitBoyutu);
        var http = HttpIstemcisi.Olustur(new SahteHttpIsleyici((_, _) => Task.FromResult(Xml(dev))));
        var servis = new TcmbKurServisi(http, onbellek: null, new SabitZaman(Cuma));

        var hata = await Assert.ThrowsAsync<KurBulunamadiException>(() => servis.KurlariGetirAsync());
        Assert.Contains("bağlantı hatası", hata.Message);
    }

    [Fact]
    public void HttpIstemcisi_YanitBoyutuSinirli()
    {
        using var http = HttpIstemcisi.Olustur();
        Assert.Equal(5 * 1024 * 1024, http.MaxResponseContentBufferSize);
    }

    [Fact]
    public async Task HataMesajinda_OnekTekKezGecer()
    {
        var servis = Servis(new SahteHttpIsleyici((_, _) => throw new HttpRequestException("ağ yok")));

        var ilk = await Assert.ThrowsAsync<KurBulunamadiException>(() => servis.KurlariGetirAsync());
        var tekrar = await Assert.ThrowsAsync<KurBulunamadiException>(() => servis.KurlariGetirAsync());   // 5 dk içinde, istek atmadan

        foreach (var hata in new[] { ilk, tekrar })
        {
            Assert.StartsWith("TCMB kurları alınamadı: ", hata.Message);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(hata.Message, "kurları alınamadı"));
        }
    }

    [Fact]
    public async Task BirSaatIcinde_OnbellektenOkunur_SaatDolunca_YenidenCekilir()
    {
        var isleyici = BasariliTcmb();
        var zaman = new SabitZaman(Cuma);
        var servis = Servis(isleyici, zaman);

        await servis.KurlariGetirAsync();
        zaman.Simdi = Cuma.AddMinutes(59);
        await servis.KurlariGetirAsync();
        await servis.KurlariGetirAsync();
        Assert.Single(isleyici.Istekler);   // her tick'te istek yok

        zaman.Simdi = Cuma.AddMinutes(61);
        await servis.KurlariGetirAsync();
        Assert.Equal(2, isleyici.Istekler.Count);
    }

    [Fact]
    public async Task TazelemeBasarisizsa_SonBasariliKurKullanilir_VeHemenTekrarDenenmez()
    {
        // Önce başarılı, sonra (hafta sonu/tatil gibi) TCMB yanıt vermiyor.
        bool basarili = true;
        var isleyici = new SahteHttpIsleyici((_, _) =>
            Task.FromResult(basarili ? Xml(OrnekXml()) : Xml("", HttpStatusCode.ServiceUnavailable)));
        var zaman = new SabitZaman(Cuma);
        var servis = Servis(isleyici, zaman);

        await servis.KurlariGetirAsync();
        basarili = false;
        zaman.Simdi = Cuma.AddHours(2);

        var kurlar = await servis.KurlariGetirAsync();
        Assert.Equal(50.7220m, kurlar.TlKarsiliklari[ParaBirimi.USD]);   // son başarılı kur
        Assert.Equal(2, isleyici.Istekler.Count);

        zaman.Simdi = zaman.Simdi.AddMinutes(1);
        await servis.KurlariGetirAsync();
        Assert.Equal(2, isleyici.Istekler.Count);   // başarısızlıktan hemen sonra tekrar istek yok
    }

    [Fact]
    public async Task UygulamaYenidenAcilinca_TcmbYanitVermezse_VeritabanindakiSonKurKullanilir()
    {
        using var vt = new BellekVeriTabani();
        var zaman = new SabitZaman(Cuma);
        await Servis(BasariliTcmb(), zaman, new VeritabaniKurOnbellegi(vt.Ayarlar)).KurlariGetirAsync();

        // Cumartesi: uygulama yeniden açıldı, TCMB yanıt vermiyor.
        zaman.Simdi = Cuma.AddDays(1);
        var hataVeren = new SahteHttpIsleyici((_, _) => throw new HttpRequestException("ağ yok"));
        var kurlar = await Servis(hataVeren, zaman, new VeritabaniKurOnbellegi(vt.Ayarlar)).KurlariGetirAsync();

        Assert.Single(hataVeren.Istekler);   // açılışta bir kez denendi
        Assert.Equal(50.7220m, kurlar.TlKarsiliklari[ParaBirimi.USD]);
        Assert.Equal(0.325672m, kurlar.TlKarsiliklari[ParaBirimi.JPY]);
        Assert.Equal(new DateOnly(2026, 11, 27), kurlar.KurTarihi);
    }

    [Fact]
    public async Task AcilistaOnbellekteTazeKurOlsaBile_TcmbdenBirKezCekilir()
    {
        var onbellek = new BellekKurOnbellegi();
        await Servis(BasariliTcmb(), onbellek: onbellek).KurlariGetirAsync();

        var ikinci = BasariliTcmb();
        await Servis(ikinci, onbellek: onbellek).KurlariGetirAsync();

        Assert.Single(ikinci.Istekler);
    }

    [Fact]
    public async Task HicKurYokVeHataVarsa_YedekliKurServisiSimulasyonaDuser()
    {
        var tcmb = Servis(new SahteHttpIsleyici((_, _) => throw new HttpRequestException("ağ yok")));
        await Assert.ThrowsAsync<KurBulunamadiException>(() => tcmb.KurlariGetirAsync());

        var piyasa = new SimuleFiyatSaglayici(seed: 1);   // örnek başlangıç USDTRY = 41
        var yedekli = new YedekliKurServisi(tcmb, new SimuleKurServisi(piyasa));
        Assert.Equal(410m, yedekli.Cevir(10m, ParaBirimi.USD, ParaBirimi.TRY));
    }

    [Fact]
    public void FrankfurterVeTcmb_AyniSoyutAtadanTurer()
    {
        // Çok biçimlilik: kullanan taraf (DovizFiyatSaglayici, YedekliKurServisi) hangisi olduğunu bilmez.
        GunlukKurServisiTemel[] servisler =
        {
            new TcmbKurServisi(new HttpClient(BasariliTcmb())),
            new FrankfurterKurServisi(new HttpClient(SahteHttpIsleyici.BasariliFrankfurter())),
        };
        Assert.Equal(new[] { "TCMB", "Frankfurter/TCMB" }, servisler.Select(s => s.KaynakAdi));
        Assert.All(servisler, s => Assert.IsAssignableFrom<IKurServisi>(s));
    }
}
