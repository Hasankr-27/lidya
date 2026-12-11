using Microsoft.EntityFrameworkCore;
using PortfolioSim.Business.Gunluk;
using PortfolioSim.Business.Kur;
using PortfolioSim.Business.Motor;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>
/// "Zehirli emir" koruması: bir emirdeki hata (sıfıra yuvarlanan tutar, taşma, beklenmeyen istisna) o emri iptal
/// ettirir; döngü kırılmaz, diğer emirler ve diğer simülasyonlar işlenmeye devam eder.
/// </summary>
public class ZehirliEmirTestleri
{
    private static Varlik Jpy() => new("JPYTRY", "Japon Yeni", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY);

    private static SahteFiyatSaglayici Fiyatlar()
    {
        var f = new SahteFiyatSaglayici();
        f.FiyatBelirle("JPYTRY", 0.2234m);
        f.FiyatBelirle("THYAO", 300m);
        f.FiyatBelirle("AAPL", 200m);
        return f;
    }

    /// <summary>Hep beklenmeyen (bizim türümüz olmayan) bir hata veren kur servisi: USD varlıkta çeviri patlar.</summary>
    private sealed class PatlayanKurServisi : IKurServisi
    {
        public decimal Cevir(decimal tutar, ParaBirimi kaynak, ParaBirimi hedef) =>
            kaynak == hedef ? tutar : throw new InvalidOperationException("Test: beklenmeyen hata");
    }

    private sealed class BellekGunlugu : IUygulamaGunlugu
    {
        public List<string> Satirlar { get; } = new();
        public void Yaz(string kaynak, string mesaj) => Satirlar.Add($"[{kaynak}] {mesaj}");
    }

    // ---- Kaynakta engelleme ----

    [Fact]
    public void AsiriBuyukAdet_EmirOlusturulurkenReddedilir()
    {
        var hesap = Ornek.TryHesap(1000m);
        var hata = Assert.Throws<GecersizEmirException>(() =>
            new PiyasaEmri(hesap, Ornek.Thyao(), EmirYonu.Al, Emir.EnBuyukAdet + 1));
        Assert.Contains("çok büyük", hata.Message);
    }

    [Fact]
    public void EnBuyukAdet_KabulEdilir()
    {
        var emir = new PiyasaEmri(Ornek.TryHesap(0m), Ornek.Thyao(), EmirYonu.Al, Emir.EnBuyukAdet);
        Assert.Null(emir.KuralIhlali());
    }

    [Fact]
    public async Task SifiraYuvarlananTutar_KayittanOnceReddedilir_VeritabaninaYazilmaz()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var s = new TestServisleri(baglam, new EmirMotoru(Fiyatlar(), Ornek.Kur()));
        var jpy = s.Varliklar.Ekle(Jpy());
        var hesap = s.Hesaplar.Olustur("Ali");
        s.Hesaplar.ParaYatir(hesap.Id, 1000m);

        // 0,01 × 0,2234 = 0,002234 TL → kuruşa yuvarlanınca 0,00
        var hata = await Assert.ThrowsAsync<GecersizEmirException>(() =>
            s.Emirler.EmirVerAsync(new PiyasaEmri(hesap, jpy, EmirYonu.Al, 0.01m)));

        Assert.Contains("Tutar çok küçük", hata.Message);
        Assert.Contains("0,01 TRY", hata.Message);
        Assert.Empty(s.Emirler.HesabinEmirleri(hesap.Id));
    }

    [Fact]
    public async Task YeterliTutar_OnKontroldenGecer_VeKaydedilir()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var s = new TestServisleri(baglam, new EmirMotoru(Fiyatlar(), Ornek.Kur()));
        var jpy = s.Varliklar.Ekle(Jpy());
        var hesap = s.Hesaplar.Olustur("Ali");
        s.Hesaplar.ParaYatir(hesap.Id, 1000m);

        var emir = await s.Emirler.EmirVerAsync(new PiyasaEmri(hesap, jpy, EmirYonu.Al, 100m));   // 22,34 TL

        Assert.Equal(EmirDurumu.Bekliyor, s.Emirler.Getir(emir.Id).Durum);
    }

    // ---- Motor: hiçbir hata dışarı taşmaz ----

    [Fact]
    public void SifiraYuvarlananTutar_MotordaIptalEdilir_HesapDegismez()
    {
        var motor = new EmirMotoru(Fiyatlar(), Ornek.Kur(), komisyonOrani: 0.001m);
        var hesap = Ornek.TryHesap(1000m);
        var emir = new PiyasaEmri(hesap, Jpy(), EmirYonu.Al, 0.01m);

        var sonuc = motor.EmirIsle(emir, 0.2234m);

        Assert.Equal(IsleyisDurumu.IptalEdildi, sonuc.Durum);
        Assert.Equal(EmirDurumu.IptalEdildi, emir.Durum);
        Assert.Contains("Tutar çok küçük", emir.IptalNedeni);
        Assert.Equal(1000m, hesap.Bakiye);
        Assert.Empty(hesap.Pozisyonlar);
    }

    [Fact]
    public void BeklenmeyenHata_EmriIptalEder_NedeniSaklar_HesapDegismez()
    {
        var motor = new EmirMotoru(Fiyatlar(), new PatlayanKurServisi());
        var hesap = Ornek.TryHesap(100_000m);
        var emir = new PiyasaEmri(hesap, Ornek.Aapl(), EmirYonu.Al, 1m);

        var sonuc = motor.EmirIsle(emir, 200m);   // exception fırlatmamalı

        Assert.Equal(IsleyisDurumu.IptalEdildi, sonuc.Durum);
        Assert.Contains("Beklenmeyen hata", emir.IptalNedeni);
        Assert.Contains("InvalidOperationException", emir.IptalNedeni);
        Assert.Equal(100_000m, hesap.Bakiye);
    }

    [Fact]
    public async Task BeklenmeyenHataVerenEmirdenSonra_DigerEmirlerVeDigerSimulasyonIslenir()
    {
        using var vt = new BellekVeriTabani();
        int zehirliId, sonrakiId, digerSimId;
        using (var baglam = vt.YeniBaglam())
        {
            var s = new TestServisleri(baglam);
            var aapl = s.Varliklar.Ekle(Ornek.Aapl());
            var thyao = s.Varliklar.Ekle(Ornek.Thyao());
            var ali = s.Hesaplar.Olustur("Ali");
            var veli = s.Hesaplar.Olustur("Veli");
            s.Hesaplar.ParaYatir(ali.Id, 100_000m);
            s.Hesaplar.ParaYatir(veli.Id, 100_000m);

            // Sıra önemli: zehirli emir (Id en küçük) önce işlenir; eskiden döngü burada kırılırdı.
            zehirliId = s.Emirler.EmirVer(new PiyasaEmri(ali, aapl, EmirYonu.Al, 1)).Id;
            sonrakiId = s.Emirler.EmirVer(new PiyasaEmri(ali, thyao, EmirYonu.Al, 10)).Id;
            digerSimId = s.Emirler.EmirVer(new PiyasaEmri(veli, thyao, EmirYonu.Al, 5)).Id;
        }

        var gunluk = new BellekGunlugu();
        using (var baglam = vt.YeniBaglam())
        {
            var motor = new EmirMotoru(Fiyatlar(), new PatlayanKurServisi());
            var emirler = new PortfolioSim.Business.Servisler.EmirServisi(
                new PortfolioSim.Data.Depolar.EmirDeposu(baglam), new PortfolioSim.Data.Depolar.IslemDeposu(baglam),
                new PortfolioSim.Data.Baglam.KayitBirimi(baglam), motor, gunluk);

            var sonuclar = await emirler.BekleyenleriIsleAsync();

            Assert.Equal(3, sonuclar.Count);
            Assert.Equal(IsleyisDurumu.IptalEdildi, sonuclar.Single(x => x.Emir.Id == zehirliId).Durum);
            Assert.Equal(IsleyisDurumu.Gerceklesti, sonuclar.Single(x => x.Emir.Id == sonrakiId).Durum);
            Assert.Equal(IsleyisDurumu.Gerceklesti, sonuclar.Single(x => x.Emir.Id == digerSimId).Durum);
        }

        using (var baglam = vt.YeniBaglam())   // yeniden açınca kalıcı olduğunu doğrula
        {
            var s = new TestServisleri(baglam);
            var zehirli = s.Emirler.Getir(zehirliId);
            Assert.Equal(EmirDurumu.IptalEdildi, zehirli.Durum);
            Assert.Contains("Beklenmeyen hata", zehirli.IptalNedeni);
            Assert.Equal(EmirDurumu.Gerceklesti, s.Emirler.Getir(sonrakiId).Durum);
            Assert.Equal(EmirDurumu.Gerceklesti, s.Emirler.Getir(digerSimId).Durum);
            Assert.Empty(s.Emirler.BekleyenleriListele());
        }

        Assert.Contains(gunluk.Satirlar, x => x.StartsWith("[Emir]") && x.Contains($"#{zehirliId}") && x.Contains("iptal edildi"));
    }

    // ---- Açılış onarımı ----

    [Fact]
    public async Task AcilisOnarimi_EskiBozukEmirleriIptalEder_SaglamlaraDokunmaz()
    {
        using var vt = new BellekVeriTabani();
        int buyukId, kucukId, saglamId;
        using (var baglam = vt.YeniBaglam())
        {
            var s = new TestServisleri(baglam);
            var thyao = s.Varliklar.Ekle(Ornek.Thyao());
            var jpy = s.Varliklar.Ekle(Jpy());
            var hesap = s.Hesaplar.Olustur("Ali");
            s.Hesaplar.ParaYatir(hesap.Id, 100_000m);

            buyukId = s.Emirler.EmirVer(new LimitEmri(hesap, thyao, EmirYonu.Al, 10, 1m)).Id;
            kucukId = s.Emirler.EmirVer(new LimitEmri(hesap, jpy, EmirYonu.Al, 0.01m, 0.1m)).Id;   // eski sürüm buna izin veriyordu
            saglamId = s.Emirler.EmirVer(new LimitEmri(hesap, thyao, EmirYonu.Al, 5, 1m)).Id;

            // Eski sürümde girilebilmiş aşırı büyük adedi doğrudan veritabanına yaz (constructor artık izin vermez).
            baglam.Emirler.Where(e => e.Id == buyukId)
                .ExecuteUpdate(x => x.SetProperty(e => e.Adet, 1_000_000_000_000_000_000_000_000_000m));
        }

        var gunluk = new BellekGunlugu();
        using (var baglam = vt.YeniBaglam())
        {
            var emirler = new PortfolioSim.Business.Servisler.EmirServisi(
                new PortfolioSim.Data.Depolar.EmirDeposu(baglam), new PortfolioSim.Data.Depolar.IslemDeposu(baglam),
                new PortfolioSim.Data.Baglam.KayitBirimi(baglam), new EmirMotoru(Fiyatlar(), Ornek.Kur()), gunluk);

            var onarilanlar = await emirler.BozukEmirleriOnarAsync();

            Assert.Equal(2, onarilanlar.Count);
        }

        using (var baglam = vt.YeniBaglam())
        {
            var s = new TestServisleri(baglam);
            Assert.Equal(EmirDurumu.IptalEdildi, s.Emirler.Getir(buyukId).Durum);
            Assert.StartsWith("Açılış onarımı:", s.Emirler.Getir(buyukId).IptalNedeni);
            Assert.Equal(EmirDurumu.IptalEdildi, s.Emirler.Getir(kucukId).Durum);
            Assert.Contains("Tutar çok küçük", s.Emirler.Getir(kucukId).IptalNedeni);
            Assert.Equal(EmirDurumu.Bekliyor, s.Emirler.Getir(saglamId).Durum);
        }

        Assert.Equal(2, gunluk.Satirlar.Count(x => x.Contains("Açılış onarımı")));
    }

    [Fact]
    public async Task AsiriBuyukAdetliEskiEmir_MotordaTasmadanIptalEdilir()
    {
        using var vt = new BellekVeriTabani();
        int id;
        using (var baglam = vt.YeniBaglam())
        {
            var s = new TestServisleri(baglam);
            var thyao = s.Varliklar.Ekle(Ornek.Thyao());
            var hesap = s.Hesaplar.Olustur("Ali");
            id = s.Emirler.EmirVer(new PiyasaEmri(hesap, thyao, EmirYonu.Al, 1)).Id;
            baglam.Emirler.Where(e => e.Id == id)
                .ExecuteUpdate(x => x.SetProperty(e => e.Adet, 79_228_162_514_264_337_593_543_950_335m));
        }

        using (var baglam = vt.YeniBaglam())
        {
            var s = new TestServisleri(baglam, new EmirMotoru(Fiyatlar(), Ornek.Kur()));
            var sonuc = Assert.Single(await s.Emirler.BekleyenleriIsleAsync());   // OverflowException fırlatmamalı
            Assert.Equal(IsleyisDurumu.IptalEdildi, sonuc.Durum);
        }
    }

    [Fact]
    public void KullaniciIptali_NedeniSaklanir()
    {
        var emir = new LimitEmri(Ornek.TryHesap(0m), Ornek.Thyao(), EmirYonu.Al, 1, 100m);
        emir.IptalEt(EmirMotoru.KullaniciIptalNedeni);
        Assert.Equal("Kullanıcı iptal etti", emir.IptalNedeni);
    }
}
