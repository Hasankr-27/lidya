using PortfolioSim.Business.Motor;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Business.YapayZeka;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>Asistana gönderilen portföy özetinin sayıları ve metni. Ağa çıkılmaz (sahte fiyat, sabit kur).</summary>
public class PortfoyOzetiTestleri
{
    /// <summary>
    /// 100.000 TRY yatırılmış hesap:
    ///   THYAO 100 adet, maliyet 30.000 TRY → fiyat 330 TRY → değer 33.000 (K/Z +3.000, +%10)
    ///   AAPL   10 adet, maliyet 20.000 TRY → fiyat 45 USD × 40 = 1.800 TRY → değer 18.000 (K/Z −2.000, −%10)
    ///   Nakit 50.000 → toplam 101.000 TRY
    /// </summary>
    internal static (Hesap Hesap, PortfoyOzetiUreticisi Uretici, SahteFiyatSaglayici Fiyatlar) OrnekPortfoy()
    {
        var hesap = Ornek.TryHesap(100_000m);
        hesap.AlisUygula(Ornek.Thyao(), 100, 30_000m);
        hesap.AlisUygula(Ornek.Aapl(), 10, 20_000m);

        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("THYAO", 330m);
        fiyatlar.FiyatBelirle("AAPL", 45m);
        var uretici = new PortfoyOzetiUreticisi(new PortfoyHesaplayici(fiyatlar, Ornek.Kur(40m)), fiyatlar);
        return (hesap, uretici, fiyatlar);
    }

    [Fact]
    public async Task Hesapla_AgirliklarDagilimVeYogunlasmaDogru()
    {
        var (hesap, uretici, _) = OrnekPortfoy();

        var b = await uretici.HesaplaAsync(hesap, [], []);

        Assert.Equal(101_000m, b.ToplamDeger);
        Assert.Equal(50_000m, b.Nakit);
        Assert.Equal(49.5m, b.NakitOrani);                 // 50.000 / 101.000
        Assert.Equal(1_000m, b.ToplamKarZarar);
        Assert.Equal(2.0m, b.ToplamKarZararYuzdesi);       // 1.000 / 50.000 maliyet

        // Değere göre büyükten küçüğe.
        Assert.Equal(new[] { "THYAO", "AAPL" }, b.Pozisyonlar.Select(p => p.Sembol));
        var thyao = b.Pozisyonlar[0];
        Assert.Equal(300m, thyao.OrtalamaMaliyet);
        Assert.Equal(3_000m, thyao.KarZarar);
        Assert.Equal(10m, thyao.KarZararYuzdesi);
        Assert.Equal(32.7m, thyao.Agirlik);                // 33.000 / 101.000
        var aapl = b.Pozisyonlar[1];
        Assert.Equal(45m, aapl.GuncelFiyat);
        Assert.Equal(ParaBirimi.USD, aapl.FiyatParaBirimi);
        Assert.Equal(-10m, aapl.KarZararYuzdesi);
        Assert.Equal(17.8m, aapl.Agirlik);                 // 18.000 / 101.000

        Assert.Equal(17.8m, b.PiyasaDagilimi[Piyasa.ABD]);
        Assert.Equal(32.7m, b.PiyasaDagilimi[Piyasa.BIST]);
        Assert.Equal(0m, b.PiyasaDagilimi[Piyasa.Doviz]);
        Assert.Equal("THYAO", b.EnBuyukPozisyon!.Sembol);
        Assert.Equal(32.7m, b.EnBuyukPozisyon.Agirlik);
    }

    [Fact]
    public async Task BekleyenEmirler_SeviyeVeUzaklik_BaskaHesabinEmriGirmez()
    {
        var (hesap, uretici, _) = OrnekPortfoy();
        var baskaHesap = Ornek.TryHesap(1_000m);
        var emirler = new Emir[]
        {
            new LimitEmri(hesap, Ornek.Aapl(), EmirYonu.Al, 5, 40m),        // fiyat 45 → seviye %11,1 aşağıda
            new StopEmri(hesap, Ornek.Thyao(), EmirYonu.Sat, 100, 300m),     // fiyat 330 → %9,1 aşağıda
            new LimitEmri(baskaHesap, Ornek.Thyao(), EmirYonu.Al, 1, 1m),     // BAŞKA hesap: özete girmemeli
        };

        var b = await uretici.HesaplaAsync(hesap, emirler, []);

        Assert.Equal(2, b.BekleyenEmirler.Count);
        var limit = b.BekleyenEmirler.Single(e => e.Tur == "Limit");
        Assert.Equal(("AAPL", EmirYonu.Al, 5m, 40m, 45m, -11.1m),
            (limit.Sembol, limit.Yon, limit.Adet, limit.Seviye!.Value, limit.GuncelFiyat!.Value, limit.UzaklikYuzdesi!.Value));
        var stop = b.BekleyenEmirler.Single(e => e.Tur == "Stop");
        Assert.Equal(-9.1m, stop.UzaklikYuzdesi);
        Assert.DoesNotContain(b.BekleyenEmirler, e => e.Seviye == 1m);
    }

    [Fact]
    public async Task SonIslemler_EnFazla5_BaskaHesabinIslemiGirmez()
    {
        var (hesap, uretici, _) = OrnekPortfoy();
        var islemler = Enumerable.Range(1, 7)
            .Select(i => new Islem(new LimitEmri(hesap, Ornek.Thyao(), EmirYonu.Al, i, 300m), 300m, 300m * i, 0m))
            .Append(new Islem(new LimitEmri(Ornek.TryHesap(0), Ornek.Aapl(), EmirYonu.Sat, 99, 1m), 1m, 99m, 0m))
            .ToList();

        var b = await uretici.HesaplaAsync(hesap, [], islemler);

        Assert.Equal(PortfoyOzetiUreticisi.SonIslemSayisi, b.SonIslemler.Count);
        Assert.All(b.SonIslemler, i => Assert.Equal("THYAO", i.Sembol));
    }

    [Fact]
    public async Task Metin_HazirSayilariIcerir_HamFiyatSerisiYok()
    {
        var (hesap, uretici, _) = OrnekPortfoy();
        var emir = new LimitEmri(hesap, Ornek.Aapl(), EmirYonu.Al, 5, 40m);

        string metin = PortfoyOzetiUreticisi.MetneCevir(await uretici.HesaplaAsync(hesap, [emir], []));

        Assert.StartsWith("PORTFÖY ÖZETİ (aktif simülasyon: \"Test Hesabı\", hesap para birimi TRY", metin);
        Assert.Contains("Toplam portföy değeri: 101.000,00 TRY | Nakit: 50.000,00 TRY (%49,5)", metin);
        Assert.Contains("Toplam kâr/zarar: +1.000,00 TRY (%+2,0)", metin);
        Assert.Contains("- THYAO (BIST): 100 adet | ort. maliyet 300,00 TRY | güncel fiyat 330,00 TRY | değer 33.000,00 TRY | K/Z +3.000,00 TRY (%+10,0) | ağırlık %32,7", metin);
        Assert.Contains("- AAPL (ABD): 10 adet | ort. maliyet 2.000,00 TRY | güncel fiyat 45,00 USD", metin);
        Assert.Contains("K/Z -2.000,00 TRY (%-10,0)", metin);
        Assert.Contains("Piyasa dağılımı: ABD %17,8 | BIST %32,7 | Döviz %0,0 | Nakit %49,5", metin);
        Assert.Contains("Yoğunlaşma: en büyük pozisyon THYAO, portföydeki payı %32,7.", metin);
        Assert.Contains("- Limit Alış AAPL 5 adet, seviye 40,00 USD (güncel fiyat 45,00 USD, seviyeye uzaklık %-11,1)", metin);
        Assert.Contains("Son işlemler: henüz işlem yok.", metin);
        Assert.True(metin.Split('\n').Length < 20, "Özet kısa olmalı");
    }

    [Fact]
    public async Task BosPortfoy_AnlamliOzetUretir()
    {
        var hesap = Ornek.TryHesap(25_000m);
        var fiyatlar = new SahteFiyatSaglayici();
        var uretici = new PortfoyOzetiUreticisi(new PortfoyHesaplayici(fiyatlar, Ornek.Kur()), fiyatlar);

        var b = await uretici.HesaplaAsync(hesap, [], []);
        string metin = PortfoyOzetiUreticisi.MetneCevir(b);

        Assert.Equal(100m, b.NakitOrani);
        Assert.Null(b.EnBuyukPozisyon);
        Assert.All(b.PiyasaDagilimi.Values, v => Assert.Equal(0m, v));
        Assert.Contains("Nakit: 25.000,00 TRY (%100,0)", metin);
        Assert.Contains("Pozisyonlar: yok. Portföyün tamamı nakit.", metin);
        Assert.Contains("Yoğunlaşma: pozisyon olmadığı için yok.", metin);
        Assert.Contains("Bekleyen emirler: yok.", metin);
        Assert.Contains("Son işlemler: henüz işlem yok.", metin);
    }

    [Fact]
    public async Task SifirBakiyeliHesap_SifiraBolmeHatasiVermez()
    {
        var fiyatlar = new SahteFiyatSaglayici();
        var uretici = new PortfoyOzetiUreticisi(new PortfoyHesaplayici(fiyatlar, Ornek.Kur()), fiyatlar);

        var b = await uretici.HesaplaAsync(Ornek.TryHesap(0), [], []);

        Assert.Equal(0m, b.NakitOrani);
        Assert.Equal(0m, b.ToplamKarZararYuzdesi);
    }

    [Fact]
    public async Task Veritabanindan_YalnizcaAktifHesapOzetlenir()
    {
        using var vt = new BellekVeriTabani(semaOlustur: false);
        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("THYAO", 300m);
        fiyatlar.FiyatBelirle("GARAN", 100m);
        var kur = Ornek.Kur();
        using var oturum = new PortfoySimOturumu(vt.Ayarlar, new EmirMotoru(fiyatlar, kur));

        var aktif = oturum.Hesaplar.Olustur("Aktif Simülasyon");
        oturum.Hesaplar.ParaYatir(aktif.Id, 10_000m);
        var diger = oturum.Hesaplar.Olustur("Gizli Diğer Hesap");
        oturum.Hesaplar.ParaYatir(diger.Id, 50_000m);

        oturum.Emirler.EmirVer(new PiyasaEmri(aktif, oturum.Varliklar.SembolIleGetir("THYAO"), EmirYonu.Al, 10));
        oturum.Emirler.EmirVer(new PiyasaEmri(diger, oturum.Varliklar.SembolIleGetir("GARAN"), EmirYonu.Al, 20));
        await oturum.Emirler.BekleyenleriIsleAsync();
        oturum.Emirler.EmirVer(new LimitEmri(diger, oturum.Varliklar.SembolIleGetir("GARAN"), EmirYonu.Al, 5, 90m));

        var uretici = new PortfoyOzetiUreticisi(new PortfoyHesaplayici(fiyatlar, kur), fiyatlar);
        string metin = await uretici.UretAsync(oturum, aktif.Id);

        Assert.Contains("\"Aktif Simülasyon\"", metin);
        Assert.Contains("- THYAO (BIST): 10 adet", metin);
        Assert.Contains("| THYAO | Alış | 10 adet | 300,00 TRY", metin);
        Assert.DoesNotContain("GARAN", metin);
        Assert.DoesNotContain("Gizli Diğer Hesap", metin);
        Assert.DoesNotContain("50.000", metin);
        Assert.Contains("Bekleyen emirler: yok.", metin);
    }
}
