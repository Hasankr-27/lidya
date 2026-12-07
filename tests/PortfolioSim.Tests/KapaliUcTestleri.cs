using System.Net;
using PortfolioSim.Business.Gecmis;
using PortfolioSim.Business.Gorunum;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Business.Sirket;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>
/// Planda kapalı API uçları (HTTP 403): veritabanında hatırlanır, uygulama yeniden açılınca (yeni nesneler) istek
/// atılmaz; 7 gün sonra ya da anahtar değişince yeniden denenir; açılırsa kayıt silinir. 401 kalıcı yazılmaz.
/// Kart, kapalı uç için hata yerine sakin bir not gösterir. Ağa çıkılmaz (SahteHttpIsleyici).
/// </summary>
public class KapaliUcTestleri
{
    private static readonly DateTime Simdi = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Uri TemelAdres = new("https://finnhub.test/api/v1/");

    private const string HedefJson = """
        {"lastUpdated":"2026-11-28 00:00:00","symbol":"AAPL","targetHigh":420,"targetLow":250,"targetMean":372.5,"targetMedian":375}
        """;

    /// <summary>price-target için verilen kodu, diğer uçlar için geçerli boş yanıtlar döndüren sahte Finnhub.</summary>
    private static SahteHttpIsleyici SahteFinnhub(Func<HttpStatusCode> hedefKodu) => new((istek, _) =>
    {
        string yol = istek.RequestUri!.AbsolutePath;
        var yanit = yol.EndsWith("stock/price-target")
            ? hedefKodu() == HttpStatusCode.OK
                ? SahteHttpIsleyici.Json(HedefJson)
                : SahteHttpIsleyici.Json("""{"error":"You don't have access to this resource."}""", hedefKodu())
            : yol.EndsWith("stock/recommendation")
                ? SahteHttpIsleyici.Json("""[{"symbol":"AAPL","period":"2026-12-01","strongBuy":12,"buy":21,"hold":13,"sell":3,"strongSell":2}]""")
                : yol.EndsWith("stock/metric") ? SahteHttpIsleyici.Json("""{"metric":{}}""")
                : SahteHttpIsleyici.Json("[]");
        return Task.FromResult(yanit);
    });

    /// <summary>Her çağrı "uygulamanın yeni bir açılışı" gibi yeni bir kaynak nesnesi kurar; ortak olan yalnızca kayıttır.</summary>
    private static FinnhubSirketVerisiKaynagi Acilis(SahteHttpIsleyici http, KapaliUcKaydi kayit, DateTime zaman,
        string anahtar = "anahtar-1") =>
        new(new HttpClient(http), anahtar, new SabitZaman(zaman), temelAdres: TemelAdres, kapaliUclar: kayit);

    private static int HedefIstekSayisi(SahteHttpIsleyici http) =>
        http.Istekler.Count(u => u.AbsolutePath.EndsWith("stock/price-target"));

    [Fact]
    public async Task Veritabani_403Hatirlanir_YeniAcilistaIstekAtilmaz()
    {
        using var vt = new BellekVeriTabani();
        var kayit = new VeritabaniKapaliUcKaydi(vt.Ayarlar);
        var http = SahteFinnhub(() => HttpStatusCode.Forbidden);

        var ilk = await Acilis(http, kayit, Simdi).GetirAsync(Ornek.Aapl());
        var ertesiGun = await Acilis(http, kayit, Simdi.AddDays(1)).GetirAsync(Ornek.Aapl());

        Assert.Equal(1, HedefIstekSayisi(http));
        Assert.True(ilk.FiyatHedefi.PlandaKapali);
        Assert.True(ertesiGun.FiyatHedefi.PlandaKapali);
        Assert.True(ertesiGun.Analist.Basarili);   // açık uçlar etkilenmez

        using var baglam = vt.YeniBaglam();
        var satir = Assert.Single(baglam.KapaliUclar);
        Assert.Equal(("Finnhub", "stock/price-target", 403), (satir.Saglayici, satir.Uc, satir.HttpKodu));
        Assert.DoesNotContain("anahtar-1", satir.AnahtarIzi);   // anahtarın kendisi saklanmaz
        Assert.Equal(KapaliUc.AnahtarIziUzunlugu, satir.AnahtarIzi.Length);
    }

    [Fact]
    public async Task YediGunSonra_BirKezYenidenDenenir_AcildiysaKayitSilinir()
    {
        using var vt = new BellekVeriTabani();
        var kayit = new VeritabaniKapaliUcKaydi(vt.Ayarlar);
        var kod = HttpStatusCode.Forbidden;
        var http = SahteFinnhub(() => kod);

        await Acilis(http, kayit, Simdi).GetirAsync(Ornek.Aapl());
        kod = HttpStatusCode.OK;   // ör. plan yükseltildi
        var sonra = await Acilis(http, kayit, Simdi + KapaliUcKaydi.YenidenDenemeSuresi).GetirAsync(Ornek.Aapl());

        Assert.Equal(2, HedefIstekSayisi(http));
        Assert.Equal(372.5m, sonra.FiyatHedefi.Veri!.Ortalama);
        using var baglam = vt.YeniBaglam();
        Assert.Empty(baglam.KapaliUclar);
    }

    [Fact]
    public async Task AnahtarDegisirse_KayitGecersiz_HemenDenenir()
    {
        var kayit = new BellekKapaliUcKaydi();
        var http = SahteFinnhub(() => HttpStatusCode.Forbidden);

        await Acilis(http, kayit, Simdi, anahtar: "ucretsiz-anahtar").GetirAsync(Ornek.Aapl());
        await Acilis(http, kayit, Simdi.AddMinutes(1), anahtar: "ucretli-anahtar").GetirAsync(Ornek.Aapl());

        Assert.Equal(2, HedefIstekSayisi(http));
    }

    [Fact]
    public async Task Http401_KaliciYazilmaz_PlandaKapaliSayilmaz()
    {
        using var vt = new BellekVeriTabani();
        var kayit = new VeritabaniKapaliUcKaydi(vt.Ayarlar);
        var http = SahteFinnhub(() => HttpStatusCode.Unauthorized);

        var veri = await Acilis(http, kayit, Simdi).GetirAsync(Ornek.Aapl());

        Assert.False(veri.FiyatHedefi.PlandaKapali);
        Assert.Contains("HTTP 401 (anahtar geçersiz)", veri.FiyatHedefi.Hata);
        using var baglam = vt.YeniBaglam();
        Assert.Empty(baglam.KapaliUclar);
    }

    [Fact]
    public void TabloYoksa_UygulamaDurmaz_UcAcikSayilir()
    {
        using var vt = new BellekVeriTabani(semaOlustur: false);   // KapaliUclar tablosu yok
        var kayit = new VeritabaniKapaliUcKaydi(vt.Ayarlar);

        kayit.KapaliIsaretle("Finnhub", "stock/price-target", "a", 403, Simdi);

        Assert.False(kayit.KapaliMi("Finnhub", "stock/price-target", "a", Simdi));
    }

    // ================= Kart =================

    [Fact]
    public async Task Kart_KapaliUclar_HataDegilSakinNotGosterir()
    {
        var http = new SahteHttpIsleyici((istek, _) => Task.FromResult(
            istek.RequestUri!.AbsolutePath.EndsWith("stock/price-target") || istek.RequestUri.AbsolutePath.EndsWith("stock/recommendation")
                ? SahteHttpIsleyici.Json("""{"error":"You don't have access to this resource."}""", HttpStatusCode.Forbidden)
                : SahteHttpIsleyici.Json("[]")));
        var veri = await Acilis(http, new BellekKapaliUcKaydi(), Simdi).GetirAsync(Ornek.Aapl());

        var kart = GorunumKartiHesaplayici.Hesapla(Ornek.Aapl(), 350m, [], veri, Simdi);
        var satirlar = GorunumKartiMetni.Satirlar(kart);
        string metin = GorunumKartiMetni.MetneCevir(kart);

        var hedef = Assert.Single(satirlar, s => s.Bolum == KartBolumu.FiyatHedefi);
        Assert.Equal(("Fiyat hedefi", "Finnhub ücretsiz planında kapalı.", KartTonu.Not), (hedef.Etiket, hedef.Deger, hedef.Ton));
        var analist = Assert.Single(satirlar, s => s.Bolum == KartBolumu.Analist);
        Assert.Equal(("Analist eğilimi", "Finnhub ücretsiz planında kapalı.", KartTonu.Not), (analist.Etiket, analist.Deger, analist.Ton));
        Assert.Contains("Fiyat hedefi: Finnhub ücretsiz planında kapalı.", metin);
        Assert.DoesNotContain("403", metin);
        Assert.DoesNotContain("ulaşılamadı", metin);
    }

    // ================= Mum verisi (geçmiş doldurma) =================

    [Fact]
    public async Task MumUcu_403Kaydedilir_SonrakiAcilistaHicIstekAtilmaz()
    {
        using var vt = new BellekVeriTabani();
        var kayit = new VeritabaniKapaliUcKaydi(vt.Ayarlar);
        var http = new SahteHttpIsleyici((_, _) =>
            Task.FromResult(SahteHttpIsleyici.Json("""{"error":"You don't have access to this resource."}""", HttpStatusCode.Forbidden)));
        var istekler = new[] { new EksikGunler(Ornek.Aapl(), [new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 1)]) };

        var gunluk1 = new List<string>();
        await new FinnhubGecmisKaynagi(new HttpClient(http), "anahtar", TimeSpan.Zero, kapaliUclar: kayit).GetirAsync(istekler, gunluk1);
        var gunluk2 = new List<string>();
        await new FinnhubGecmisKaynagi(new HttpClient(http), "anahtar", TimeSpan.Zero, kapaliUclar: kayit).GetirAsync(istekler, gunluk2);

        Assert.Single(http.Istekler);
        Assert.Contains(gunluk2, s => s.Contains("istek atılmadan atlandı"));
        Assert.True(kayit.KapaliMi("Finnhub", FinnhubGecmisKaynagi.MumUcu, "anahtar", DateTime.UtcNow));
    }
}
