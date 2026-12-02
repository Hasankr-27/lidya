using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Motor;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Business.YapayZeka;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>Asistanın tek varlık özeti: dönemsel değişim, aralık, pozisyon ve alım etkisi. Ağa çıkılmaz.</summary>
public class VarlikOzetiTestleri
{
    private static readonly DateTime Simdi = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    private static FiyatKaydi Kayit(Varlik v, int gunOnce, decimal fiyat) =>
        new(v, fiyat, Simdi.AddDays(-gunOnce), FiyatKaydiTuru.Gunluk, "Test");

    /// <summary>PortfoyOzetiTestleri'ndeki örnek portföy (THYAO 330 TRY, AAPL 45 USD, kur 40, nakit 50.000) için üretici.</summary>
    private static (Hesap Hesap, VarlikOzetiUreticisi Uretici, SahteFiyatSaglayici Fiyatlar) Ornek_()
    {
        var (hesap, _, fiyatlar) = PortfoyOzetiTestleri.OrnekPortfoy();
        var uretici = new VarlikOzetiUreticisi(new PortfoyHesaplayici(fiyatlar, Ornek.Kur(40m)), fiyatlar, Ornek.Kur(40m), 0.001m);
        return (hesap, uretici, fiyatlar);
    }

    // ================= 30 günlük değişim ve aralık =================

    [Fact]
    public async Task Donem_30GunlukDegisimVeAralik_DonemDisiKayitSayilmaz()
    {
        var (hesap, uretici, fiyatlar) = Ornek_();
        var aapl = Ornek.Aapl();
        fiyatlar.FiyatBelirle("AAPL", 120m);
        var gecmis = new[]
        {
            Kayit(aapl, 40, 50m),    // 30 günden eski: ne değişime ne aralığa girer
            Kayit(aapl, 29, 100m),   // dönemin ilk kaydı
            Kayit(aapl, 20, 90m),    // en düşük
            Kayit(aapl, 10, 130m),   // en yüksek
            Kayit(aapl, 1, 115m),    // önceki kapanış
        };

        var b = await uretici.HesaplaAsync(aapl, hesap, [], gecmis, null, Simdi);

        Assert.NotNull(b.Donem);
        Assert.Equal(100m, b.Donem.IlkFiyat);
        Assert.Equal(20.0m, b.Donem.DegisimYuzdesi);        // 100 → 120
        Assert.Equal(90m, b.Donem.EnDusuk);
        Assert.Equal(130m, b.Donem.EnYuksek);
        Assert.Equal(4, b.Donem.KayitSayisi);
        Assert.Equal(115m, b.OncekiKapanis);
        Assert.Equal(4.3m, b.GunlukDegisimYuzdesi);         // 115 → 120 = %4,35
    }

    [Fact]
    public async Task Donem_GuncelFiyatAraliginDisindaysa_AralikGuncelFiyatiKapsar()
    {
        var (hesap, uretici, fiyatlar) = Ornek_();
        var aapl = Ornek.Aapl();
        fiyatlar.FiyatBelirle("AAPL", 80m);

        var b = await uretici.HesaplaAsync(aapl, hesap, [], [Kayit(aapl, 15, 100m), Kayit(aapl, 5, 110m)], null, Simdi);

        Assert.Equal(80m, b.Donem!.EnDusuk);
        Assert.Equal(110m, b.Donem.EnYuksek);
        Assert.Equal(-20.0m, b.Donem.DegisimYuzdesi);
    }

    [Fact]
    public async Task Donem_GecmisYoksa_HesaplanamadiDer_SayiUydurmaz()
    {
        var (hesap, uretici, _) = Ornek_();

        var b = await uretici.HesaplaAsync(Ornek.Aapl(), hesap, [], [], null, Simdi);
        string metin = VarlikOzetiUreticisi.MetneCevir(b, Simdi);

        Assert.Null(b.Donem);
        Assert.Null(b.GunlukDegisimYuzdesi);
        Assert.Contains("fiyat geçmişi yok", metin);
        Assert.Contains("Günlük değişim: bilinmiyor", metin);
    }

    // ================= Pozisyon =================

    [Fact]
    public async Task PozisyonYokken_OzetPozisyonYokDer()
    {
        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("AAPL", 45m);
        var uretici = new VarlikOzetiUreticisi(new PortfoyHesaplayici(fiyatlar, Ornek.Kur(40m)), fiyatlar, Ornek.Kur(40m), 0.001m);
        var hesap = Ornek.TryHesap(10_000m);

        var b = await uretici.HesaplaAsync(Ornek.Aapl(), hesap, [], [], null, Simdi);
        string metin = VarlikOzetiUreticisi.MetneCevir(b, Simdi);

        Assert.Null(b.Pozisyon);
        Assert.Contains("Pozisyon: yok", metin);
        Assert.Contains("Bu varlıkta bekleyen emir: yok.", metin);
    }

    [Fact]
    public async Task PozisyonVarken_AdetMaliyetKarZararVeAgirlikVerilir()
    {
        var (hesap, uretici, _) = Ornek_();

        var b = await uretici.HesaplaAsync(Ornek.Thyao(), hesap, [], [], null, Simdi);
        string metin = VarlikOzetiUreticisi.MetneCevir(b, Simdi);

        Assert.NotNull(b.Pozisyon);
        Assert.Equal(100m, b.Pozisyon.Adet);
        Assert.Equal(300m, b.Pozisyon.OrtalamaMaliyet);
        Assert.Equal(3_000m, b.Pozisyon.KarZarar);
        Assert.Equal(32.7m, b.Pozisyon.Agirlik);           // 33.000 / 101.000
        Assert.Contains("Pozisyon: 100 adet | ort. maliyet 300,00 TRY | değer 33.000,00 TRY | K/Z +3.000,00 TRY (%+10,0) | portföydeki ağırlık %32,7", metin);
    }

    [Fact]
    public async Task BekleyenEmirler_YalnizcaBuVarlikVeBuHesap()
    {
        var (hesap, uretici, _) = Ornek_();
        var baska = Ornek.TryHesap(1_000m);
        var emirler = new Emir[]
        {
            new LimitEmri(hesap, Ornek.Aapl(), EmirYonu.Al, 5, 40m),     // girer
            new StopEmri(hesap, Ornek.Thyao(), EmirYonu.Sat, 100, 300m),  // başka varlık
            new LimitEmri(baska, Ornek.Aapl(), EmirYonu.Al, 1, 1m),       // başka hesap
        };

        var b = await uretici.HesaplaAsync(Ornek.Aapl(), hesap, emirler, [], null, Simdi);

        var emir = Assert.Single(b.BekleyenEmirler);
        Assert.Equal(40m, emir.Seviye);
        Assert.Equal(-11.1m, emir.UzaklikYuzdesi);            // 45 → 40
    }

    // ================= Alım etkisi =================

    [Fact]
    public async Task Alim_AdetBelirtilince_KurKomisyonVeAlimSonrasiAgirlik()
    {
        var (hesap, uretici, _) = Ornek_();

        var b = await uretici.HesaplaAsync(Ornek.Aapl(), hesap, [], [], 10m, Simdi);

        var a = b.Alim;
        Assert.True(a.AdetBelirtildi);
        Assert.Equal(40m, a.Kur);
        Assert.Equal(18_000m, a.Tutar);                     // 10 × 45 USD × 40
        Assert.Equal(18m, a.Komisyon);                      // binde 1
        Assert.Equal(18_018m, a.ToplamMaliyet);
        Assert.True(a.NakitYeterli);
        Assert.Equal(35.6m, a.AlimSonrasiAgirlik);          // (18.000 mevcut + 18.000) / (101.000 − 18)
        Assert.Equal(27m, a.AlinabilecekEnFazlaAdet);       // 50.000 / (1.800 × 1,001) = 27,7
    }

    [Fact]
    public async Task Alim_NakitYetmezse_YetersizVeEksikTutar_AgirlikYok()
    {
        var (hesap, uretici, _) = Ornek_();

        var b = await uretici.HesaplaAsync(Ornek.Aapl(), hesap, [], [], 100m, Simdi);
        string metin = VarlikOzetiUreticisi.MetneCevir(b, Simdi);

        Assert.False(b.Alim.NakitYeterli);
        Assert.Null(b.Alim.AlimSonrasiAgirlik);
        Assert.Contains("nakit YETERSİZ (eksik 130.180,00 TRY)", metin);   // 180.180 − 50.000
    }

    [Fact]
    public async Task Alim_AdetYoksa_BirAdetIcinHesaplanir_TlVarliktaKurYok()
    {
        var (hesap, uretici, _) = Ornek_();

        var b = await uretici.HesaplaAsync(Ornek.Thyao(), hesap, [], [], null, Simdi);
        string metin = VarlikOzetiUreticisi.MetneCevir(b, Simdi);

        Assert.False(b.Alim.AdetBelirtildi);
        Assert.Equal(1m, b.Alim.Adet);
        Assert.Null(b.Alim.Kur);
        Assert.Equal(330.33m, b.Alim.ToplamMaliyet);
        Assert.Equal(151m, b.Alim.AlinabilecekEnFazlaAdet);   // 50.000 / 330,33
        Assert.Contains("adet belirtilmedi, 1 adet için", metin);
    }

    // ================= Veritabanından uçtan uca =================

    [Fact]
    public async Task UretAsync_VeritabanindanOkur_SadeceIstenenVarlik()
    {
        using var vt = new BellekVeriTabani(semaOlustur: false);   // oturum migration ile kurar
        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("AAPL", 110m);
        var kur = Ornek.Kur(40m);
        using var oturum = new PortfoySimOturumu(vt.Ayarlar, new EmirMotoru(fiyatlar, kur));
        var hesap = oturum.Hesaplar.Olustur("Test");
        oturum.Hesaplar.ParaYatir(hesap.Id, 100_000m);
        var aapl = oturum.Varliklar.SembolIleGetir("AAPL");
        var thyao = oturum.Varliklar.SembolIleGetir("THYAO");
        oturum.FiyatGecmisi.KaydetGerekirse([(aapl, 100m, "Test"), (thyao, 999m, "Test")], Simdi.AddDays(-3));
        var uretici = new VarlikOzetiUreticisi(new PortfoyHesaplayici(fiyatlar, kur), fiyatlar, kur, 0m);

        string metin = (await uretici.UretAsync(oturum, hesap.Id, new VarlikOzetiIstegi("aapl", 2m), null, Simdi)).Metin;

        Assert.StartsWith(VarlikOzetiUreticisi.Baslik + ": AAPL — Apple", metin);
        Assert.Contains("değişim %+10,0 (ilk fiyat 100,00 USD)", metin);
        Assert.DoesNotContain("999", metin);
        Assert.Contains("Alım etkisi (2 adet", metin);
    }
}
