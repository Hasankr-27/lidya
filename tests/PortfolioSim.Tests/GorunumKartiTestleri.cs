using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Gorunum;
using PortfolioSim.Business.Motor;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Business.Sirket;
using PortfolioSim.Business.YapayZeka;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>
/// Görünüm kartı: analist eğilimi, fiyat hedefi farkı, 30 günlük değişim, aralıktaki konum, 20/50 günlük hareketli
/// ortalama ve BIST/dövizde eksik verinin açıkça yazılması. Hepsi koddan hesaplanır; ağa çıkılmaz.
/// </summary>
public class GorunumKartiTestleri
{
    private static readonly DateTime Simdi = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    private static FiyatKaydi Gunluk(Varlik v, int gunOnce, decimal fiyat) =>
        new(v, fiyat, FiyatKaynaklari.GunlukZaman(DateOnly.FromDateTime(Simdi).AddDays(-gunOnce)), FiyatKaydiTuru.Gunluk, "Test");

    private static AnalistGorunumu Analist(int gucluAl, int al, int tut, int sat, int gucluSat) =>
        new(new DateOnly(2026, 11, 1), gucluAl, al, tut, sat, gucluSat, "Finnhub");

    private static SirketVerisi AbdVerisi(UcSonucu<FiyatHedefi>? hedef = null) => new("AAPL", true,
        UcSonucu<IReadOnlyList<HaberBasligi>>.Tamam([]),
        UcSonucu<AnalistGorunumu>.Tamam(Analist(13, 24, 7, 0, 0)),
        UcSonucu<TemelVeriler>.Alinamadi("test"),
        hedef ?? UcSonucu<FiyatHedefi>.Tamam(new FiyatHedefi(372.5m, 375m, 420m, 250m, new DateOnly(2026, 11, 28), "Finnhub")));

    // ================= Analist eğilimi =================

    [Fact]
    public void Analist_AlYaridanFazla_OlumluVeOranlar()
    {
        var a = GorunumKartiHesaplayici.AnalistiYorumla(Analist(13, 24, 7, 0, 0))!;

        Assert.Equal(AnalistEgilimi.Olumlu, a.Egilim);
        Assert.Equal((37, 7, 0), (a.Al, a.Tut, a.Sat));
        Assert.Equal(84.1m, a.AlOrani);   // 37 / 44
        Assert.Equal(15.9m, a.TutOrani);
        Assert.Equal(0m, a.SatOrani);
    }

    [Fact]
    public void Analist_SatYaridanFazla_Olumsuz()
    {
        var a = GorunumKartiHesaplayici.AnalistiYorumla(Analist(0, 1, 2, 5, 4))!;

        Assert.Equal(AnalistEgilimi.Olumsuz, a.Egilim);
        Assert.Equal(75m, a.SatOrani);    // 9 / 12
    }

    [Theory]
    [InlineData(5, 5, 15, 3, 2)]   // çoğunluk "tut"
    [InlineData(5, 5, 5, 3, 2)]    // al tam yarı: yarıdan FAZLA değil
    public void Analist_HicbirTarafYariyiGecmezse_Karisik(int gucluAl, int al, int tut, int sat, int gucluSat)
    {
        Assert.Equal(AnalistEgilimi.Karisik, GorunumKartiHesaplayici.AnalistiYorumla(Analist(gucluAl, al, tut, sat, gucluSat))!.Egilim);
    }

    [Fact]
    public void Analist_ToplamSifir_Yorumlanmaz()
    {
        Assert.Null(GorunumKartiHesaplayici.AnalistiYorumla(Analist(0, 0, 0, 0, 0)));
    }

    // ================= Fiyat hedefi =================

    [Theory]
    [InlineData(350, 6.4, 1)]     // hedef 372,5 güncel fiyatın üstünde ▲
    [InlineData(400, -6.9, -1)]   // altında ▼
    public void FiyatHedefi_FarkYuzdesiVeYon(decimal guncel, decimal fark, int yon)
    {
        var f = GorunumKartiHesaplayici.HedefFarki(new FiyatHedefi(372.5m, null, null, null, null, "Finnhub"), guncel);

        Assert.Equal(fark, f.FarkYuzdesi);
        Assert.Equal(yon, f.Yon);
    }

    // ================= Teknik görünüm =================

    [Theory]
    [InlineData(100, AraliktakiKonum.AltUcteBir, 25)]    // aralık 90–130
    [InlineData(115, AraliktakiKonum.OrtaUcteBir, 63)]
    [InlineData(125, AraliktakiKonum.UstUcteBir, 88)]
    public void Teknik_AraliktakiKonum_UcteBirler(decimal guncel, AraliktakiKonum konum, decimal yuzde)
    {
        var aapl = Ornek.Aapl();
        var gecmis = new[] { Gunluk(aapl, 25, 110m), Gunluk(aapl, 15, 90m), Gunluk(aapl, 5, 130m) };

        var t = GorunumKartiHesaplayici.TeknikHesapla(gecmis, guncel, Simdi);

        Assert.Equal(konum, t.Konum);
        Assert.Equal(yuzde, t.KonumYuzdesi);
        Assert.Equal(90m, t.Donem!.EnDusuk);
        Assert.Equal(130m, t.Donem.EnYuksek);
    }

    [Fact]
    public void Teknik_AralikYoksa_KonumBelirsiz()
    {
        var aapl = Ornek.Aapl();

        var t = GorunumKartiHesaplayici.TeknikHesapla([Gunluk(aapl, 3, 100m)], 100m, Simdi);

        Assert.Equal(AraliktakiKonum.Belirsiz, t.Konum);
        Assert.Null(t.KonumYuzdesi);
    }

    [Fact]
    public void Teknik_HareketliOrtalama20_GunSonuKapanislardan_BugunSayilmaz_50Yetersiz()
    {
        var aapl = Ornek.Aapl();
        // 25 gün önceden düne kadar her gün bir kapanış: 1, 2, ..., 25 (dün = 25).
        var gecmis = Enumerable.Range(1, 25).Select(i => Gunluk(aapl, 26 - i, i)).ToList();
        // Dün gün içinde daha ERKEN bir dakikalık kayıt: kapanış o günün SON kaydıdır, bu sayılmaz.
        gecmis.Add(new FiyatKaydi(aapl, 999m, Simdi.Date.AddDays(-1).AddHours(8), FiyatKaydiTuru.Dakikalik, "Canlı"));
        // Bugünün kaydı: gün kapanmadığı için ortalamaya girmez.
        gecmis.Add(new FiyatKaydi(aapl, 777m, Simdi.AddHours(-1), FiyatKaydiTuru.Dakikalik, "Canlı"));

        var t = GorunumKartiHesaplayici.TeknikHesapla(gecmis, 31m, Simdi);

        Assert.Equal(15.5m, t.Ortalama20.Deger);           // (6 + ... + 25) / 20
        Assert.Equal(100.0m, t.Ortalama20.FarkYuzdesi);    // 31 fiyat ortalamanın iki katı
        Assert.False(t.Ortalama50.Yeterli);
        Assert.Equal(25, t.Ortalama50.MevcutKapanis);
    }

    [Fact]
    public void Teknik_50GunlukKapanisVarsa_Ortalama50Hesaplanir()
    {
        var aapl = Ornek.Aapl();
        var gecmis = Enumerable.Range(1, 60).Select(i => Gunluk(aapl, 61 - i, 100m + i)).ToList();   // dün = 160

        var t = GorunumKartiHesaplayici.TeknikHesapla(gecmis, 160m, Simdi);

        Assert.Equal(135.5m, t.Ortalama50.Deger);          // (111 + ... + 160) / 50
        Assert.Equal(18.1m, t.Ortalama50.FarkYuzdesi);
    }

    // ================= Kart ve satırları =================

    [Fact]
    public void AbdHissesi_KartUcBolumu_KaynakVeTarihleGosterir()
    {
        var kart = GorunumKartiHesaplayici.Hesapla(Ornek.Aapl(), 350m, [], AbdVerisi(), Simdi);
        var satirlar = GorunumKartiMetni.Satirlar(kart);

        Assert.Contains(satirlar, s => s is { Bolum: KartBolumu.Analist, Deger: "Olumlu ▲", Ton: KartTonu.Olumlu });
        Assert.Contains(satirlar, s => s.Bolum == KartBolumu.Analist && s.Deger == "Finnhub, 01.11.2026 dönemi");
        Assert.Contains(satirlar, s => s.Bolum == KartBolumu.FiyatHedefi && s.Deger.Contains("%+6,4 ▲") && s.Ton == KartTonu.Olumlu);
        Assert.Contains(satirlar, s => s.Bolum == KartBolumu.FiyatHedefi && s.Deger == "Finnhub, 28.11.2026");
        Assert.Contains(satirlar, s => s.Bolum == KartBolumu.Teknik && s.Deger == GorunumKarti.TeknikNotu);
    }

    [Fact]
    public void FiyatHedefiAlinamazsa_UlasilamadiVeNedeni()
    {
        var kart = GorunumKartiHesaplayici.Hesapla(Ornek.Aapl(), 350m, [],
            AbdVerisi(UcSonucu<FiyatHedefi>.Alinamadi("Finnhub HTTP 403 (anahtar geçersiz ya da bu uç planda kapalı)")), Simdi);

        var hedef = Assert.Single(GorunumKartiMetni.Satirlar(kart), s => s.Bolum == KartBolumu.FiyatHedefi);
        Assert.Equal(KartTonu.Eksik, hedef.Ton);
        Assert.StartsWith("Veriye ulaşılamadı (Finnhub HTTP 403", hedef.Deger);
    }

    [Fact]
    public void BistVarligi_YalnizcaTeknik_AnalistVeHedefEksikDiye()
    {
        var thyao = Ornek.Thyao();
        var kart = GorunumKartiHesaplayici.Hesapla(thyao, 300m, [Gunluk(thyao, 10, 280m), Gunluk(thyao, 2, 310m)],
            SirketVerisi.Desteklenmeyen("THYAO"), Simdi);
        var satirlar = GorunumKartiMetni.Satirlar(kart);

        Assert.False(kart.AnalistVerisiVar);
        Assert.Contains(satirlar, s => s is { Bolum: KartBolumu.Analist, Ton: KartTonu.Eksik } && s.Deger.Contains("analist verisi yok"));
        Assert.Contains(satirlar, s => s is { Bolum: KartBolumu.FiyatHedefi, Ton: KartTonu.Eksik } && s.Deger.Contains("fiyat hedefi verisi yok"));
        Assert.Contains(satirlar, s => s.Bolum == KartBolumu.Teknik && s.Etiket == "30 günlük değişim" && s.Deger.StartsWith("%+7,1"));
        Assert.Contains(satirlar, s => s.Etiket == "20 günlük ortalama" && s.Deger.StartsWith("Yetersiz veri (2 günlük kapanış var, 20 gerekli)"));
    }

    [Fact]
    public void GecmisYoksa_TeknikHesaplanamadiDer()
    {
        var kart = GorunumKartiHesaplayici.Hesapla(Ornek.Aapl(), 350m, [], AbdVerisi(), Simdi);

        Assert.Contains(GorunumKartiMetni.Satirlar(kart), s => s.Ton == KartTonu.Eksik && s.Deger.StartsWith("Fiyat geçmişi yok"));
    }

    [Fact]
    public void ModelMetni_RolKuraliSatirlarVeSabitUyari()
    {
        var kart = GorunumKartiHesaplayici.Hesapla(Ornek.Aapl(), 350m, [], AbdVerisi(), Simdi);

        string metin = GorunumKartiMetni.MetneCevir(kart);

        Assert.StartsWith(GorunumKartiMetni.Baslik + ": AAPL", metin);
        Assert.Contains("Kendi yönlü tahminini ekleme", metin);
        Assert.Contains("- Eğilim: Olumlu ▲", metin);
        Assert.EndsWith($"\"{GorunumKarti.SabitUyari}\"", metin);
    }

    [Fact]
    public void SabitUyari_IstenenMetin()
    {
        Assert.Equal("Analist beklentileri bir tahmindir, gerçekleşme garantisi yoktur. Bu kart bilgi amaçlıdır, yatırım tavsiyesi değildir.",
            GorunumKarti.SabitUyari);
    }

    [Fact]
    public void SistemTalimati_KartiAciklarYonluTahminEklemez()
    {
        string talimat = SistemTalimati.Olustur(0.001m);

        Assert.Contains("Kendi yönlü tahminini EKLEME", talimat);
        Assert.Contains("\"bence yükselir\"", talimat);
        Assert.Contains("geçmiş veriden hesaplanmış aritmetik değerlerdir", talimat);
    }

    // ================= Uçtan uca =================

    [Fact]
    public async Task UretAsync_KartUretir_AsistanCevabinaTasinir()
    {
        using var vt = new BellekVeriTabani(semaOlustur: false);
        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("THYAO", 300m);
        var kur = Ornek.Kur(40m);
        using var oturum = new PortfoySimOturumu(vt.Ayarlar, new EmirMotoru(fiyatlar, kur));
        var hesap = oturum.Hesaplar.Olustur("Test");
        oturum.Hesaplar.ParaYatir(hesap.Id, 10_000m);
        var thyao = oturum.Varliklar.SembolIleGetir("THYAO");
        oturum.FiyatGecmisi.KaydetGerekirse([(thyao, 280m, "Test")], Simdi.AddDays(-60));   // 30 günden eski: yalnızca ortalamalara girer
        oturum.FiyatGecmisi.KaydetGerekirse([(thyao, 290m, "Test")], Simdi.AddDays(-3));
        var uretici = new VarlikOzetiUreticisi(new PortfoyHesaplayici(fiyatlar, kur), fiyatlar, kur, 0m);

        var d = await uretici.UretAsync(oturum, hesap.Id, new VarlikOzetiIstegi("THYAO", null), SirketVerisi.Desteklenmeyen("THYAO"), Simdi);

        Assert.NotNull(d.Kart);
        Assert.Equal(2, d.Kart.Teknik.Ortalama20.MevcutKapanis);   // 60 gün önceki kayıt da okundu
        Assert.Equal(290m, d.Kart.Teknik.Donem!.IlkFiyat);          // ama 30 günlük dönemde değil
        Assert.Contains(GorunumKartiMetni.Baslik, d.Metin);

        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), SistemTalimati.Olustur(0m),
            varlikOzetiKaynagi: (_, _) => Task.FromResult<VarlikDegerlendirmesi?>(d));
        var cevap = await asistan.SorAsync("THYAO alayım mı?");

        Assert.Same(d.Kart, Assert.Single(cevap.Kartlar!));
    }
}
