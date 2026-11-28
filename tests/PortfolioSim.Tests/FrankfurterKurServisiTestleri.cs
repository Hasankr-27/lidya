using System.Net;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Tests;

/// <summary>Frankfurter kur servisini sahte HTTP yanıtlarıyla test eder; gerçek API'ye istek atılmaz.</summary>
public class FrankfurterKurServisiTestleri
{
    private static readonly DateTimeOffset Cumartesi = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);

    private static FrankfurterKurServisi Servis(SahteHttpIsleyici isleyici, TimeProvider? zaman = null,
        IKurOnbellegi? onbellek = null, TimeSpan? zamanAsimi = null) =>
        new(new HttpClient(isleyici), onbellek, zaman ?? new SabitZaman(Cumartesi), zamanAsimi: zamanAsimi);

    [Fact]
    public async Task BasariliYanit_KurlarOkunurVeCeviriYapilir()
    {
        var isleyici = SahteHttpIsleyici.BasariliFrankfurter();
        var servis = Servis(isleyici);

        var kurlar = await servis.KurlariGetirAsync();

        Assert.Equal(50.63215m, kurlar.TlKarsiliklari[ParaBirimi.USD]);
        Assert.Equal(0.3179915m, kurlar.TlKarsiliklari[ParaBirimi.JPY]);   // 1 JPY başına
        Assert.Equal(new DateOnly(2026, 11, 27), kurlar.KurTarihi);       // cumartesi: son iş günü (cuma)
        Assert.Equal(FrankfurterKurServisi.KaynakAdi, kurlar.Kaynak);
        Assert.Equal(5, isleyici.Istekler.Count);
        Assert.Contains(isleyici.Istekler, u => u.AbsoluteUri == "https://api.frankfurter.dev/v2/providers/tcmb/rate/usd/try");

        Assert.Equal(506.3215m, servis.Cevir(10m, ParaBirimi.USD, ParaBirimi.TRY));
    }

    [Fact]
    public async Task Sunucu500Donerse_KurBulunamadiException()
    {
        var isleyici = new SahteHttpIsleyici((_, _) =>
            Task.FromResult(SahteHttpIsleyici.Json("""{"status":500}""", HttpStatusCode.InternalServerError)));

        var hata = await Assert.ThrowsAsync<KurBulunamadiException>(() => Servis(isleyici).KurlariGetirAsync());
        Assert.Contains("500", hata.Message);
    }

    [Fact]
    public async Task GecersizJson_KurBulunamadiException()
    {
        var isleyici = new SahteHttpIsleyici((_, _) => Task.FromResult(SahteHttpIsleyici.Json("<html>bakım</html>")));

        var hata = await Assert.ThrowsAsync<KurBulunamadiException>(() => Servis(isleyici).KurlariGetirAsync());
        Assert.Contains("JSON", hata.Message);
    }

    [Fact]
    public async Task BeklenmeyenBicim_KurBulunamadiException()
    {
        // Geçerli JSON ama kur sıfır: kabul edilmemeli.
        var isleyici = new SahteHttpIsleyici((_, _) =>
            Task.FromResult(SahteHttpIsleyici.Json("""{"date":"2026-11-27","base":"USD","quote":"TRY","rate":0}""")));

        await Assert.ThrowsAsync<KurBulunamadiException>(() => Servis(isleyici).KurlariGetirAsync());
    }

    [Fact]
    public async Task ZamanAsimi_KurBulunamadiException()
    {
        // Sunucu hiç cevap vermiyor; servis kendi zaman aşımıyla vazgeçmeli.
        var isleyici = new SahteHttpIsleyici(async (_, iptal) =>
        {
            await Task.Delay(Timeout.Infinite, iptal);
            return SahteHttpIsleyici.Json("{}");
        });

        var hata = await Assert.ThrowsAsync<KurBulunamadiException>(() =>
            Servis(isleyici, zamanAsimi: TimeSpan.FromMilliseconds(100)).KurlariGetirAsync());
        Assert.Contains("yanıt vermedi", hata.Message);
    }

    [Fact]
    public async Task AyniGunIkinciCagri_IstekAtmazOnbellektenOkur_ErtesiGunYenidenCeker()
    {
        var isleyici = SahteHttpIsleyici.BasariliFrankfurter();
        var zaman = new SabitZaman(Cumartesi);
        var servis = Servis(isleyici, zaman);

        await servis.KurlariGetirAsync();
        zaman.Simdi = Cumartesi.AddHours(10);   // aynı gün, akşam
        await servis.KurlariGetirAsync();
        Assert.Equal(5, isleyici.Istekler.Count);   // ikinci çağrıda istek yok

        zaman.Simdi = Cumartesi.AddDays(1);      // ertesi gün
        await servis.KurlariGetirAsync();
        Assert.Equal(10, isleyici.Istekler.Count);
    }

    [Fact]
    public async Task OrtakOnbellek_YeniServisAyniGunIstekAtmaz()
    {
        // Uygulama gün içinde kapatılıp açıldı: yeni servis örneği önbellekteki bugünkü kurları kullanır.
        var onbellek = new BellekKurOnbellegi();
        var ilkIsleyici = SahteHttpIsleyici.BasariliFrankfurter();
        await Servis(ilkIsleyici, onbellek: onbellek).KurlariGetirAsync();

        var ikinciIsleyici = SahteHttpIsleyici.BasariliFrankfurter();
        var kurlar = await Servis(ikinciIsleyici, onbellek: onbellek).KurlariGetirAsync();

        Assert.Empty(ikinciIsleyici.Istekler);
        Assert.Equal(50.63215m, kurlar.TlKarsiliklari[ParaBirimi.USD]);
    }

    [Fact]
    public void KurlarYuklenmedenCeviri_KurBulunamadi_YedekliServisSimulasyonaDuser()
    {
        var frankfurter = Servis(SahteHttpIsleyici.BasariliFrankfurter());
        Assert.Throws<KurBulunamadiException>(() => frankfurter.Cevir(1m, ParaBirimi.USD, ParaBirimi.TRY));

        var piyasa = new SimuleFiyatSaglayici(seed: 1);   // örnek başlangıç USDTRY = 41
        var yedekli = new YedekliKurServisi(frankfurter, new SimuleKurServisi(piyasa));

        Assert.Equal(410m, yedekli.Cevir(10m, ParaBirimi.USD, ParaBirimi.TRY));
        Assert.Single(yedekli.Gunluk);
    }
}

/// <summary>Kurların veritabanı önbelleğine yazılıp okunduğunu bellekteki SQLite ile doğrular.</summary>
public class KurVeritabaniOnbellegiTestleri
{
    [Fact]
    public async Task KurlarVeritabaninaYazilir_UygulamaYenidenAcilincaIstekAtilmaz()
    {
        using var vt = new BellekVeriTabani();
        var zaman = new SabitZaman(new DateTimeOffset(2026, 11, 28, 9, 0, 0, TimeSpan.Zero));

        var ilk = SahteHttpIsleyici.BasariliFrankfurter();
        await new FrankfurterKurServisi(new HttpClient(ilk), new VeritabaniKurOnbellegi(vt.Ayarlar), zaman).KurlariGetirAsync();
        Assert.Equal(5, ilk.Istekler.Count);

        // Aynı gün yeni bir servis (uygulama yeniden açıldı): kurlar veritabanından gelir.
        var ikinci = SahteHttpIsleyici.BasariliFrankfurter();
        var kurlar = await new FrankfurterKurServisi(new HttpClient(ikinci), new VeritabaniKurOnbellegi(vt.Ayarlar), zaman)
            .KurlariGetirAsync();
        Assert.Empty(ikinci.Istekler);
        Assert.Equal(50.63215m, kurlar.TlKarsiliklari[ParaBirimi.USD]);
        Assert.Equal(new DateOnly(2026, 11, 27), kurlar.KurTarihi);

        // Ertesi gün: yeniden çekilir ve kayıtlar çoğalmaz, güncellenir.
        zaman.Simdi = zaman.Simdi.AddDays(1);
        var ucuncu = SahteHttpIsleyici.BasariliFrankfurter(tarih: "2026-11-27");
        await new FrankfurterKurServisi(new HttpClient(ucuncu), new VeritabaniKurOnbellegi(vt.Ayarlar), zaman).KurlariGetirAsync();
        Assert.Equal(5, ucuncu.Istekler.Count);
        using var baglam = vt.YeniBaglam();
        Assert.Equal(5, baglam.Kurlar.Count());
    }
}
