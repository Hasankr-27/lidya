using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PortfolioSim.Business.Gecmis;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>
/// Geçmiş doldurma: TCMB arşivi, Finnhub mum verisi, simüle BIST geçmişi; yalnızca eksik günlerin istenmesi
/// ve günlük kayıtların saklanması. Gerçek API'ye istek atılmaz (SahteHttpIsleyici), bekleme süreleri sıfırdır.
///
/// Bugün 01.12.2026 Salı kabul edilir; 5 iş günlük pencere: 24, 25, 26, 27, 30 Kasım (hafta sonu ve bugün hariç).
/// </summary>
public class GecmisDoldurmaTestleri
{
    private static readonly DateTimeOffset Bugun = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private const int GunSayisi = 5;
    private static readonly DateOnly Tatil = new(2026, 11, 26);   // bu testlerde TCMB'nin dosya yayımlamadığı gün

    private static DateOnly G(int gun) => new(2026, 11, gun);

    private static Varlik Usd() => new("USDTRY", "ABD Doları / Türk Lirası", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY);
    private static Varlik Eur() => new("EURTRY", "Euro / Türk Lirası", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY);
    private static Varlik Msft() => new("MSFT", "Microsoft", VarlikTuru.Hisse, Piyasa.ABD, ParaBirimi.USD);

    private static void VarliklariEkle(BellekVeriTabani vt, params Varlik[] varliklar)
    {
        using var baglam = vt.YeniBaglam();
        baglam.Varliklar.AddRange(varliklar);
        baglam.SaveChanges();
    }

    private static GecmisDoldurucu Doldurucu(BellekVeriTabani vt, TimeProvider zaman, params IGecmisFiyatKaynagi[] kaynaklar) =>
        new(vt.Ayarlar, kaynaklar, zaman, GunSayisi);

    private static List<FiyatKaydi> GunlukKayitlar(BellekVeriTabani vt)
    {
        using var baglam = vt.YeniBaglam();
        return baglam.FiyatGecmisi.Include(f => f.Varlik).Where(f => f.Tur == FiyatKaydiTuru.Gunluk).ToList()
            .OrderBy(f => f.Zaman).ThenBy(f => f.VarlikId).ToList();
    }

    // ================= İş günü penceresi =================

    [Fact]
    public void GunlukPencere_HaftaSonunuVeBugunuAtlar_EskidenYeniyeSiralar()
    {
        var gunler = GunlukPencere.IsGunleri(DateOnly.FromDateTime(Bugun.UtcDateTime), GunSayisi);
        Assert.Equal([G(24), G(25), G(26), G(27), G(30)], gunler);
    }

    // ================= TCMB =================

    /// <summary>
    /// TCMB arşiv XML'i (gerçek dosyanın kısaltılmışı): 5 para birimi, JPY 100 birim üzerinden.
    /// TCMB ondalık ayırıcı olarak nokta kullanır, bu yüzden sayılar InvariantCulture ile yazılır.
    /// </summary>
    private static string TcmbXml(DateOnly gun, decimal usdSatis)
    {
        string Sayi(decimal d) => d.ToString(CultureInfo.InvariantCulture);
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <Tarih_Date Tarih="{gun.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}">
              <Currency CurrencyCode="USD"><Unit>1</Unit><ForexSelling>{Sayi(usdSatis)}</ForexSelling></Currency>
              <Currency CurrencyCode="EUR"><Unit>1</Unit><ForexSelling>55.5</ForexSelling></Currency>
              <Currency CurrencyCode="GBP"><Unit>1</Unit><ForexSelling>66.3</ForexSelling></Currency>
              <Currency CurrencyCode="CHF"><Unit>1</Unit><ForexSelling>60.7</ForexSelling></Currency>
              <Currency CurrencyCode="JPY"><Unit>100</Unit><ForexSelling>31.8</ForexSelling></Currency>
            </Tarih_Date>
            """;
    }

    private static HttpResponseMessage XmlYanit(string xml) =>
        new(HttpStatusCode.OK) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") };

    /// <summary>Adresteki günün dosyasını döner (USD satış = 50 + gün/100); <see cref="Tatil"/> için 404.</summary>
    private static SahteHttpIsleyici SahteTcmb() => new((istek, _) =>
    {
        // .../kurlar/202611/27112026.xml → 27.11.2026
        string dosya = istek.RequestUri!.Segments[^1].Replace(".xml", "");
        var gun = DateOnly.ParseExact(dosya, "ddMMyyyy", CultureInfo.InvariantCulture);
        return Task.FromResult(gun == Tatil
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : XmlYanit(TcmbXml(gun, 50m + gun.Day / 100m)));
    });

    [Fact]
    public async Task Tcmb_GunBasinaTekIstekAtar_TatiliAtlar_KurlariGunlukKayitOlarakYazar()
    {
        using var vt = new BellekVeriTabani();
        VarliklariEkle(vt, Usd(), Eur(), Ornek.Aapl());
        var http = SahteTcmb();
        var tcmb = new TcmbGecmisKaynagi(new HttpClient(http), istekAraligi: TimeSpan.Zero);

        var rapor = await Doldurucu(vt, new SabitZaman(Bugun), tcmb).DoldurAsync();

        // 5 gün için 5 istek (iki döviz çifti aynı dosyadan dolar); adres biçimi YYYYMM/DDMMYYYY.xml.
        Assert.Equal(5, http.Istekler.Count);
        Assert.Equal("https://www.tcmb.gov.tr/kurlar/202611/24112026.xml", http.Istekler[0].ToString());

        var kayitlar = GunlukKayitlar(vt);
        Assert.Equal(8, kayitlar.Count);   // 4 gün × 2 çift; tatil yok, AAPL'ye dokunulmaz
        Assert.All(kayitlar, k => Assert.Equal(FiyatKaynaklari.Tcmb, k.Kaynak));
        Assert.DoesNotContain(kayitlar, k => k.Zaman == FiyatKaynaklari.GunlukZaman(Tatil));
        Assert.Equal(50.27m, kayitlar.Single(k => k.Varlik.Sembol == "USDTRY" && k.Zaman == FiyatKaynaklari.GunlukZaman(G(27))).Fiyat);
        Assert.Contains(rapor.Gunluk, s => s.Contains("tatil"));
        Assert.Equal(8, rapor.Eklenenler.Count);
    }

    [Fact]
    public async Task IkinciAcilista_SadeceEksikGunlerIstenir_YeniGunGelinceO_Tamamlanir()
    {
        using var vt = new BellekVeriTabani();
        VarliklariEkle(vt, Usd());
        var zaman = new SabitZaman(Bugun);

        await Doldurucu(vt, zaman, new TcmbGecmisKaynagi(new HttpClient(SahteTcmb()), TimeSpan.Zero)).DoldurAsync();

        // Aynı gün tekrar açıldı: yalnızca dosyası olmayan tatil günü yeniden denenir, kayıt çoğalmaz.
        var http2 = SahteTcmb();
        var rapor2 = await Doldurucu(vt, zaman, new TcmbGecmisKaynagi(new HttpClient(http2), TimeSpan.Zero)).DoldurAsync();
        Assert.Single(http2.Istekler);
        Assert.Empty(rapor2.Eklenenler);
        Assert.Equal(4, GunlukKayitlar(vt).Count);

        // Ertesi gün (Çarşamba) açıldı: pencereye 1 Aralık girdi, o tamamlanır.
        zaman.Simdi = Bugun.AddDays(1);
        var http3 = SahteTcmb();
        var rapor3 = await Doldurucu(vt, zaman, new TcmbGecmisKaynagi(new HttpClient(http3), TimeSpan.Zero)).DoldurAsync();
        Assert.Equal(2, http3.Istekler.Count);   // tatil + 01.12
        Assert.Equal(new DateOnly(2026, 12, 1), DateOnly.FromDateTime(Assert.Single(rapor3.Eklenenler).Zaman));
    }

    [Fact]
    public async Task Tcmb_DosyaBaskaGununKurunuVerirse_OGunKaydedilmez()
    {
        using var vt = new BellekVeriTabani();
        VarliklariEkle(vt, Usd());
        // Her istekte 20.11 tarihli dosya döner (tatilde önceki iş gününü vermek gibi).
        var http = new SahteHttpIsleyici((_, _) => Task.FromResult(XmlYanit(TcmbXml(G(20), 50m))));

        await Doldurucu(vt, new SabitZaman(Bugun), new TcmbGecmisKaynagi(new HttpClient(http), TimeSpan.Zero)).DoldurAsync();

        Assert.Empty(GunlukKayitlar(vt));
    }

    [Fact]
    public async Task Tcmb_AgHatasindaHataVermez_GunlugeYazarVeDevamEder()
    {
        using var vt = new BellekVeriTabani();
        VarliklariEkle(vt, Usd());
        var http = new SahteHttpIsleyici((_, _) => throw new HttpRequestException("bağlantı reddedildi"));

        var rapor = await Doldurucu(vt, new SabitZaman(Bugun), new TcmbGecmisKaynagi(new HttpClient(http), TimeSpan.Zero)).DoldurAsync();

        Assert.Equal(GunSayisi, http.Istekler.Count);   // bir günün hatası diğerlerini durdurmaz
        Assert.Equal(GunSayisi, rapor.Gunluk.Count(s => s.Contains("alınamadı")));
        Assert.Empty(GunlukKayitlar(vt));
    }

    // ================= Finnhub =================

    [Fact]
    public async Task Finnhub_ErisimYoksa_HataVermez_GunlugeYazar_DigerSembollereIstekAtmaz()
    {
        using var vt = new BellekVeriTabani();
        VarliklariEkle(vt, Ornek.Aapl(), Msft());
        var http = new SahteHttpIsleyici((_, _) =>
            Task.FromResult(SahteHttpIsleyici.Json("""{"error":"You don't have access to this resource."}""", HttpStatusCode.Forbidden)));

        var rapor = await Doldurucu(vt, new SabitZaman(Bugun),
            new FinnhubGecmisKaynagi(new HttpClient(http), "test-anahtar", TimeSpan.Zero)).DoldurAsync();

        Assert.Single(http.Istekler);
        Assert.Contains(rapor.Gunluk, s => s.Contains("erişim yok"));
        Assert.Empty(GunlukKayitlar(vt));
    }

    [Fact]
    public async Task Finnhub_MumVerisiniGunlukKayitlaraCevirir_AnahtarAdresteGorunmez()
    {
        using var vt = new BellekVeriTabani();
        VarliklariEkle(vt, Ornek.Aapl());
        string? token = null;
        var http = new SahteHttpIsleyici((istek, _) =>
        {
            token = istek.Headers.GetValues("X-Finnhub-Token").Single();
            long Unix(DateOnly g) => new DateTimeOffset(g.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).ToUnixTimeSeconds();
            // 26.11 ABD'de tatil (Şükran Günü): mum yok.
            string json = $$"""{"s":"ok","t":[{{Unix(G(24))}},{{Unix(G(25))}},{{Unix(G(27))}},{{Unix(G(30))}}],"c":[230.5,231,232.25,233]}""";
            return Task.FromResult(SahteHttpIsleyici.Json(json));
        });

        await Doldurucu(vt, new SabitZaman(Bugun), new FinnhubGecmisKaynagi(new HttpClient(http), "test-anahtar", TimeSpan.Zero)).DoldurAsync();

        var istek = Assert.Single(http.Istekler);
        Assert.Contains("stock/candle?symbol=AAPL&resolution=D", istek.ToString());
        Assert.DoesNotContain("test-anahtar", istek.ToString());
        Assert.Equal("test-anahtar", token);

        var kayitlar = GunlukKayitlar(vt);
        Assert.Equal([230.5m, 231m, 232.25m, 233m], kayitlar.Select(k => k.Fiyat).ToList());
        Assert.All(kayitlar, k => Assert.Equal(FiyatKaynaklari.Finnhub, k.Kaynak));
    }

    [Fact]
    public async Task Finnhub_AnahtarYoksa_HicIstekAtmaz()
    {
        using var vt = new BellekVeriTabani();
        VarliklariEkle(vt, Ornek.Aapl());
        var http = new SahteHttpIsleyici((_, _) => Task.FromResult(SahteHttpIsleyici.Json("{}")));

        var rapor = await Doldurucu(vt, new SabitZaman(Bugun), new FinnhubGecmisKaynagi(new HttpClient(http), null, TimeSpan.Zero)).DoldurAsync();

        Assert.Empty(http.Istekler);
        Assert.Contains(rapor.Gunluk, s => s.Contains("tanımlı değil"));
    }

    // ================= Simüle geçmiş (BIST) =================

    [Fact]
    public async Task SimuleGecmis_BistIcinTumGunleriUretir_KaynagiIsaretler_Tekrarlanabilir()
    {
        var fiyatlar = new Dictionary<string, decimal> { ["THYAO"] = 300m };   // GARAN'ın fiyatı yok: atlanır

        async Task<List<FiyatKaydi>> Uret()
        {
            using var vt = new BellekVeriTabani();
            VarliklariEkle(vt, Ornek.Thyao(),
                new Varlik("GARAN", "Garanti BBVA", VarlikTuru.Hisse, Piyasa.BIST, ParaBirimi.TRY));
            var rapor = await Doldurucu(vt, new SabitZaman(Bugun), new SimuleGecmisKaynagi(fiyatlar)).DoldurAsync();
            Assert.Contains(rapor.Gunluk, s => s.Contains("GARAN"));
            return GunlukKayitlar(vt);
        }

        var kayitlar = await Uret();
        Assert.Equal(GunSayisi, kayitlar.Count);
        Assert.All(kayitlar, k => Assert.Equal(FiyatKaynaklari.SimuleGecmis, k.Kaynak));

        // Günden güne en fazla %1,5 (yuvarlama payıyla) ve son gün bugünkü fiyata yakın.
        var seri = kayitlar.Select(k => k.Fiyat).Append(300m).ToList();
        for (int i = 1; i < seri.Count; i++)
            Assert.InRange(Math.Abs(seri[i] / seri[i - 1] - 1), 0m, 0.0155m);

        // Aynı sembol aynı geçmişi üretir (grafik her açılışta farklı uydurma veri göstermez).
        Assert.Equal(kayitlar.Select(k => k.Fiyat), (await Uret()).Select(k => k.Fiyat));
    }

    // ================= Saklama ve gösterim =================

    [Fact]
    public void GunlukKayitlar_PencereKadarSaklanir_DakikaliklarIse7Gun()
    {
        using var vt = new BellekVeriTabani();
        var simdi = Bugun.UtcDateTime;
        var pencere = GunlukPencere.IsGunleri(DateOnly.FromDateTime(simdi));   // varsayılan pencere (60 iş günü)
        using (var baglam = vt.YeniBaglam())
        {
            var aapl = Ornek.Aapl();
            baglam.Varliklar.Add(aapl);
            baglam.FiyatGecmisi.AddRange(
                new FiyatKaydi(aapl, 1m, FiyatKaynaklari.GunlukZaman(pencere[0].AddDays(-1)), FiyatKaydiTuru.Gunluk, "TCMB"),   // pencere dışı
                new FiyatKaydi(aapl, 2m, FiyatKaynaklari.GunlukZaman(pencere[0]), FiyatKaydiTuru.Gunluk, "TCMB"),              // pencerenin ilk günü: kalır
                new FiyatKaydi(aapl, 3m, simdi.AddDays(-8), FiyatKaydiTuru.Dakikalik, "Canlı"),                              // 7 günden eski
                new FiyatKaydi(aapl, 4m, simdi.AddDays(-2), FiyatKaydiTuru.Dakikalik, "Canlı"),                              // kalır, ama 24 saatten eski
                new FiyatKaydi(aapl, 5m, simdi.AddHours(-1), FiyatKaydiTuru.Dakikalik, "Canlı"));
            baglam.SaveChanges();
        }

        using (var baglam = vt.YeniBaglam())
        {
            var servis = new FiyatGecmisiServisi(new FiyatGecmisiDeposu(baglam));
            Assert.Equal(2, servis.EskileriTemizle(simdi));

            // Grafik: günlükler pencere kadar geriye gider, dakikalıklar son 24 saat.
            Assert.Equal([2m, 5m], servis.GosterimKayitlari(simdi).Select(k => k.Fiyat).ToList());
        }
    }

    [Fact]
    public async Task Migration_KaynakVeTurSutunlariniKurar_DoldurucuDosyaVeritabanindaCalisir()
    {
        // Gerçek migration zinciri (EnsureCreated değil) + oturumun yüklediği katalog ile uçtan uca.
        using var vt = new BellekVeriTabani(semaOlustur: false);
        using (var baglam = vt.YeniBaglam())
            VeriTabaniBaslatici.Hazirla(baglam);

        var fiyatlar = new Dictionary<string, decimal> { ["THYAO"] = 300m, ["GARAN"] = 120m };
        var rapor = await Doldurucu(vt, new SabitZaman(Bugun), new SimuleGecmisKaynagi(fiyatlar)).DoldurAsync();

        Assert.Equal(2 * GunSayisi, rapor.Eklenenler.Count);
        Assert.Contains("Simüle geçmiş", rapor.Ozet);
        Assert.All(GunlukKayitlar(vt), k => Assert.Equal(FiyatKaydiTuru.Gunluk, k.Tur));
    }
}
