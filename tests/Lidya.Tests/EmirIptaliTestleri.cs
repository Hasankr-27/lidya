using Lidya.Business.Motor;
using Lidya.Business.YapayZeka;
using Lidya.Data.Baglam;
using Lidya.Domain.Emirler;
using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;

namespace Lidya.Tests;

/// <summary>
/// Bekleyen emir iptali: asistan iptal isteğinde eşleşen bekleyen emirleri yalnızca LİSTELER (iptal kartı), hiçbirini
/// iptal etmez; iptal kullanıcının "İptal et" düğmesiyle (EmirIptalTaslagi.Uygula) olur. Kayıt silinmez, durum
/// "İptal edildi", neden "Kullanıcı iptali". Bir simülasyonun kartı başka simülasyonda çalışmaz.
/// Bellekteki SQLite ile çalışır; gerçek API'ye gidilmez.
/// </summary>
public sealed class EmirIptaliTestleri : IDisposable
{
    private readonly BellekVeriTabani _vt = new();
    private readonly LidyaContext _baglam;
    private readonly SahteFiyatSaglayici _fiyatlar = new();
    private readonly TestServisleri _s;
    private readonly Hesap _hesap;
    private readonly Hesap _digerHesap;
    private readonly Emir _thyaoAlis;     // limit alış 150 (fiyat 300: gerçekleşmez)
    private readonly Emir _thyaoSatis;    // stop satış 250 (fiyat 300: gerçekleşmez)
    private readonly Emir _aaplAlis;      // limit alış 100 USD (fiyat 235: gerçekleşmez)
    private readonly Emir _digerThyao;    // başka simülasyonda bekleyen THYAO emri

    public EmirIptaliTestleri()
    {
        _fiyatlar.FiyatBelirle("THYAO", 300m);
        _fiyatlar.FiyatBelirle("AAPL", 235m);
        _fiyatlar.FiyatBelirle("MSFT", 400m);

        _baglam = _vt.YeniBaglam();
        _s = new TestServisleri(_baglam, new EmirMotoru(_fiyatlar, Ornek.Kur(40m)));
        foreach (var v in VarlikKatalogu.Olustur())
            _s.Varliklar.Ekle(v);

        _hesap = _s.Hesaplar.Olustur("Uzun vadeli");
        _s.Hesaplar.ParaYatir(_hesap.Id, 100_000m);
        _digerHesap = _s.Hesaplar.Olustur("Kısa vadeli");
        _s.Hesaplar.ParaYatir(_digerHesap.Id, 100_000m);

        var thyao = _s.Varliklar.SembolIleGetir("THYAO");
        var aapl = _s.Varliklar.SembolIleGetir("AAPL");

        // Satış için pozisyon gerekir: önce 10 THYAO alınır (piyasa emri hemen gerçekleşir).
        _s.Emirler.EmirVer(new PiyasaEmri(_hesap, thyao, EmirYonu.Al, 10));
        _s.Emirler.BekleyenleriIsleAsync().GetAwaiter().GetResult();

        _thyaoAlis = _s.Emirler.EmirVer(new LimitEmri(_hesap, thyao, EmirYonu.Al, 5, 150m));
        _thyaoSatis = _s.Emirler.EmirVer(new StopEmri(_hesap, thyao, EmirYonu.Sat, 5, 250m));
        _aaplAlis = _s.Emirler.EmirVer(new LimitEmri(_hesap, aapl, EmirYonu.Al, 2, 100m));
        _digerThyao = _s.Emirler.EmirVer(new LimitEmri(_digerHesap, thyao, EmirYonu.Al, 3, 150m));
    }

    public void Dispose()
    {
        _baglam.Dispose();
        _vt.Dispose();
    }

    private AsistanServisi Asistan(int? hesapId = null, bool simulasyonAcik = true) =>
        new(new SahteYapayZekaServisi(0m), SistemTalimati.Olustur(0m),
            emirIptalleri: new EmirIptalServisi(_ =>
                Task.FromResult(simulasyonAcik ? IptalOrtami.Olustur(_s.Emirler, hesapId ?? _hesap.Id) : null)));

    private EmirDurumu DurumuOku(Emir emir)
    {
        using var yeni = _vt.YeniBaglam();   // veritabanındaki gerçek durum (bellekteki nesne değil)
        return new TestServisleri(yeni).Emirler.Getir(emir.Id).Durum;
    }

    private void HicbirEmirIptalEdilmedi()
    {
        foreach (var e in new[] { _thyaoAlis, _thyaoSatis, _aaplAlis, _digerThyao })
            Assert.Equal(EmirDurumu.Bekliyor, DurumuOku(e));
    }

    // ================= Niyet =================

    [Theory]
    [InlineData("THYAO emrimi iptal et")]
    [InlineData("Bekleyen emirlerimi iptal et")]
    [InlineData("AAPL alış emrimi iptal eder misin?")]
    [InlineData("dolar emrimi iptal etmek istiyorum")]
    [InlineData("THYAO'yu iptal et")]
    [InlineData("Emirlerimin hepsini iptal edin")]
    public void IptalIstegi_EmirIptaliNiyetidir(string mesaj) =>
        Assert.Equal(SoruNiyeti.EmirIptali, NiyetSiniflandirici.Siniflandir(mesaj));

    [Theory]
    [InlineData("Emir nasıl iptal edilir?")]
    [InlineData("İptal edilen emirlerim neler?")]
    [InlineData("Emri iptal etmek ne demek?")]
    [InlineData("Limit emri nedir?")]
    [InlineData("iptal et")]                      // neyin iptal edileceği belli değil
    [InlineData("AAPL'yi 340 dolardan 5 adet al")]
    public void IptalIstegiOlmayanlar(string mesaj) =>
        Assert.NotEqual(SoruNiyeti.EmirIptali, NiyetSiniflandirici.Siniflandir(mesaj));

    // ================= Kart: listeler, iptal etmez =================

    [Fact]
    public async Task SembolluIstek_YalnizcaOVarligiBekleyenEmirleriListelenir_HicbiriIptalEdilmez()
    {
        var cevap = await Asistan().SorAsync("THYAO emrimi iptal et");

        var taslak = Assert.IsType<EmirIptalTaslagi>(cevap.IptalTaslagi);
        Assert.True(taslak.OnayBekliyor);
        Assert.Equal(_hesap.Id, taslak.HesapId);
        Assert.Equal(new[] { _thyaoAlis.Id, _thyaoSatis.Id }, taslak.Emirler.Select(e => e.EmirId));   // AAPL ve başka simülasyon yok
        Assert.Equal($"No {_thyaoAlis.Id} · THYAO · limit alış · 5 adet @ 150,00 TRY", taslak.Emirler[0].Aciklama);
        Assert.Equal($"No {_thyaoSatis.Id} · THYAO · stop satış · 5 adet @ 250,00 TRY", taslak.Emirler[1].Aciklama);
        Assert.Contains("ben iptal etmedim", taslak.Metin);
        Assert.Equal(EmirIptalServisi.Kaynak, cevap.Kaynak);
        HicbirEmirIptalEdilmedi();
    }

    [Fact]
    public async Task BekleyenEmirlerimiIptalEt_SimulasyonunTumBekleyenleri_BaskaSimulasyonunkiYok()
    {
        var taslak = (await Asistan().SorAsync("Bekleyen emirlerimi iptal et")).IptalTaslagi!;

        Assert.Equal(new[] { _thyaoAlis.Id, _thyaoSatis.Id, _aaplAlis.Id }, taslak.Emirler.Select(e => e.EmirId));
        Assert.DoesNotContain(taslak.Emirler, e => e.EmirId == _digerThyao.Id);
        HicbirEmirIptalEdilmedi();
    }

    [Fact]
    public async Task YonBelirtilirse_YalnizcaOYondekiEmirler()
    {
        var taslak = (await Asistan().SorAsync("THYAO satış emrimi iptal et")).IptalTaslagi!;

        Assert.Equal(_thyaoSatis.Id, Assert.Single(taslak.Emirler).EmirId);
    }

    // ================= "İptal et" =================

    [Fact]
    public async Task Uygula_DurumIptalEdildi_NedenKullaniciIptali_KayitSilinmez()
    {
        var taslak = (await Asistan().SorAsync("THYAO emrimi iptal et")).IptalTaslagi!;
        int emirSayisi = _s.Emirler.HesabinEmirleri(_hesap.Id).Count;

        var sonuclar = taslak.Uygula(_s.Emirler, _hesap.Id);

        Assert.All(sonuclar, s => Assert.True(s.IptalEdildi));
        using var yeni = _vt.YeniBaglam();
        var emirler = new TestServisleri(yeni).Emirler;
        Assert.Equal(emirSayisi, emirler.HesabinEmirleri(_hesap.Id).Count);   // silinmedi
        foreach (var e in new[] { _thyaoAlis, _thyaoSatis })
        {
            var okunan = emirler.Getir(e.Id);
            Assert.Equal(EmirDurumu.IptalEdildi, okunan.Durum);
            Assert.Equal("Kullanıcı iptali", okunan.IptalNedeni);
        }
        Assert.Equal(EmirDurumu.Bekliyor, emirler.Getir(_aaplAlis.Id).Durum);
        Assert.Equal(EmirDurumu.Bekliyor, emirler.Getir(_digerThyao.Id).Durum);
        Assert.StartsWith($"✓ 2 emir iptal edildi (No {_thyaoAlis.Id}, No {_thyaoSatis.Id}).", EmirIptalTaslagi.SonucMetni(sonuclar));
    }

    [Fact]
    public async Task BaskaSimulasyondaUygulanamaz_HicbirEmirDegismez()
    {
        var taslak = (await Asistan().SorAsync("THYAO emrimi iptal et")).IptalTaslagi!;

        var ex = Assert.Throws<GecersizEmirException>(() => taslak.Uygula(_s.Emirler, _digerHesap.Id));

        Assert.Equal(EmirIptalTaslagi.BaskaSimulasyonMesaji, ex.Message);
        HicbirEmirIptalEdilmedi();
    }

    [Fact]
    public void KullaniciIptaliYap_BaskaSimulasyonunEmriIptalEdilmez()
    {
        var sonuc = Assert.Single(_s.Emirler.KullaniciIptaliYap(_hesap.Id, [_digerThyao.Id]));

        Assert.False(sonuc.IptalEdildi);
        Assert.Contains("açık simülasyona ait değil", sonuc.Neden);
        Assert.Equal(EmirDurumu.Bekliyor, DurumuOku(_digerThyao));
    }

    [Fact]
    public async Task KartGosterildiktenSonraGerceklesenEmir_IptalEdilmez_AnlasilirMesaj()
    {
        var taslak = (await Asistan().SorAsync("THYAO emrimi iptal et")).IptalTaslagi!;
        _fiyatlar.FiyatBelirle("THYAO", 140m);         // limit alış 150 koşulu sağlanır (stop satış 250 da tetiklenir)
        await _s.Emirler.BekleyenleriIsleAsync();
        Assert.Equal(EmirDurumu.Gerceklesti, DurumuOku(_thyaoAlis));

        var sonuc = taslak.Uygula(_s.Emirler, _hesap.Id).First(s => s.EmirId == _thyaoAlis.Id);

        Assert.False(sonuc.IptalEdildi);
        Assert.Equal($"No {_thyaoAlis.Id} THYAO emri gerçekleşmiş; gerçekleşmiş emir iptal edilemez.", sonuc.Neden);
        Assert.Equal(EmirDurumu.Gerceklesti, DurumuOku(_thyaoAlis));
    }

    // ================= Eşleşen bekleyen emir yok =================

    [Fact]
    public async Task GerceklesmisEmir_KartYok_AnlasilirMesaj()
    {
        var msft = _s.Varliklar.SembolIleGetir("MSFT");
        var emir = _s.Emirler.EmirVer(new PiyasaEmri(_hesap, msft, EmirYonu.Al, 1));
        await _s.Emirler.BekleyenleriIsleAsync();

        var taslak = (await Asistan().SorAsync("MSFT emrimi iptal et")).IptalTaslagi!;

        Assert.False(taslak.OnayBekliyor);
        Assert.Contains("MSFT için bekleyen emrin yok.", taslak.Metin);
        Assert.Contains($"Son MSFT emrin (No {emir.Id}) gerçekleşmiş; gerçekleşmiş emir iptal edilemez.", taslak.Metin);
        Assert.Contains("Bekleyen emirlerin:", taslak.Metin);
    }

    [Fact]
    public async Task BekleyenEmirYoksa_KartYok()
    {
        _s.Emirler.KullaniciIptaliYap(_hesap.Id, [_thyaoAlis.Id, _thyaoSatis.Id, _aaplAlis.Id]);

        var taslak = (await Asistan().SorAsync("Bekleyen emirlerimi iptal et")).IptalTaslagi!;

        Assert.False(taslak.OnayBekliyor);
        Assert.Equal("Bu simülasyonda bekleyen emrin yok; iptal edilecek emir bulunamadı.", taslak.Metin);
        Assert.Throws<GecersizEmirException>(() => taslak.Uygula(_s.Emirler, _hesap.Id));
    }

    [Fact]
    public async Task SimulasyonAcikDegilse_KartYok()
    {
        var taslak = (await Asistan(simulasyonAcik: false).SorAsync("THYAO emrimi iptal et")).IptalTaslagi!;

        Assert.False(taslak.OnayBekliyor);
        Assert.Null(taslak.HesapId);
        HicbirEmirIptalEdilmedi();
    }

    [Fact]
    public async Task BaskaSimulasyondaHazirlananKart_OSimulasyonunEmirleriniListeler()
    {
        var taslak = (await Asistan(hesapId: _digerHesap.Id).SorAsync("THYAO emrimi iptal et")).IptalTaslagi!;

        Assert.Equal(_digerHesap.Id, taslak.HesapId);
        Assert.Equal(_digerThyao.Id, Assert.Single(taslak.Emirler).EmirId);
        Assert.Throws<GecersizEmirException>(() => taslak.Uygula(_s.Emirler, _hesap.Id));
        HicbirEmirIptalEdilmedi();
    }

    // ================= Elle iptal (Emirler sekmesi) =================

    [Fact]
    public async Task ElleIptal_GerceklesmisEmirde_OkunurMesaj()
    {
        var msft = _s.Varliklar.SembolIleGetir("MSFT");
        var emir = _s.Emirler.EmirVer(new PiyasaEmri(_hesap, msft, EmirYonu.Al, 1));
        await _s.Emirler.BekleyenleriIsleAsync();

        var ex = Assert.Throws<GecersizEmirException>(() => _s.Emirler.IptalEt(emir.Id));

        Assert.Contains("gerçekleşmiş olduğu için iptal edilemez", ex.Message);
        Assert.DoesNotContain("Gerceklesti", ex.Message);   // enum adı değil, Türkçe durum adı
    }

    [Fact]
    public void ElleIptal_NedenKullaniciIptali()
    {
        _s.Emirler.IptalEt(_aaplAlis.Id);

        using var yeni = _vt.YeniBaglam();
        var okunan = new TestServisleri(yeni).Emirler.Getir(_aaplAlis.Id);
        Assert.Equal(EmirDurumu.IptalEdildi, okunan.Durum);
        Assert.Equal(EmirMotoru.KullaniciIptalNedeni, okunan.IptalNedeni);
        Assert.Equal("Kullanıcı iptali", okunan.IptalNedeni);
    }
}
