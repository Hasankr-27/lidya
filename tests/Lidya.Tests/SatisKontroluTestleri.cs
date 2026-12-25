using Lidya.Business.Motor;
using Lidya.Business.Servisler;
using Lidya.Business.YapayZeka;
using Lidya.Data.Baglam;
using Lidya.Data.Depolar;
using Lidya.Domain.Emirler;
using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;

namespace Lidya.Tests;

/// <summary>
/// Satış emri kuralı: satılabilir adet = pozisyon − aynı varlıktaki bekleyen satışlar. Kuralı aşan satış emri
/// (piyasa, limit, stop) KAYDEDİLMEDEN reddedilir. Bellekteki gerçek SQLite ile; ağa çıkılmaz.
/// </summary>
public sealed class SatisKontroluTestleri : IDisposable
{
    private readonly BellekVeriTabani _vt = new();
    private readonly LidyaContext _baglam;
    private readonly TestServisleri _s;
    private readonly int _hesapId;

    public SatisKontroluTestleri()
    {
        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("THYAO", 300m);
        fiyatlar.FiyatBelirle("GARAN", 130m);
        fiyatlar.FiyatBelirle("AAPL", 200m);

        _baglam = _vt.YeniBaglam();
        _s = new TestServisleri(_baglam, new EmirMotoru(fiyatlar, Ornek.Kur(40m)));
        foreach (var v in VarlikKatalogu.Olustur())
            _s.Varliklar.Ekle(v);
        _hesapId = _s.Hesaplar.Olustur("Simülasyon 1").Id;
        _s.Hesaplar.ParaYatir(_hesapId, 100_000m);
    }

    public void Dispose()
    {
        _baglam.Dispose();
        _vt.Dispose();
    }

    private Hesap Hesap => _s.Hesaplar.Getir(_hesapId);
    private Varlik V(string sembol) => _s.Varliklar.SembolIleGetir(sembol);

    /// <summary>Piyasa emriyle alıp hemen işler: hesapta gerçek bir pozisyon oluşur.</summary>
    private async Task PozisyonAl(string sembol, decimal adet)
    {
        _s.Emirler.EmirVer(new PiyasaEmri(Hesap, V(sembol), EmirYonu.Al, adet));
        await _s.Emirler.BekleyenleriIsleAsync();
        Assert.Equal(adet, Hesap.PozisyonBul(V(sembol))!.Adet);
    }

    private static Emir Satis(string tur, Hesap hesap, Varlik varlik, decimal adet) => tur switch
    {
        "Piyasa" => new PiyasaEmri(hesap, varlik, EmirYonu.Sat, adet),
        "Limit" => new LimitEmri(hesap, varlik, EmirYonu.Sat, adet, 400m),
        _ => new StopEmri(hesap, varlik, EmirYonu.Sat, adet, 280m),
    };

    private int BekleyenSayisi() => _s.Emirler.HesabinEmirleri(_hesapId).Count(e => e.Durum == EmirDurumu.Bekliyor);

    // ================= Pozisyon yok =================

    [Theory]
    [InlineData("Piyasa")]
    [InlineData("Limit")]
    [InlineData("Stop")]
    public async Task PozisyonYoksa_HerTurSatisReddedilir_Kaydedilmez(string tur)
    {
        var hata = await Assert.ThrowsAsync<SatilabilirAdetAsildiException>(() =>
            _s.Emirler.EmirVerAsync(Satis(tur, Hesap, V("THYAO"), 10)));

        Assert.Equal("THYAO pozisyonunuz yok, satış emri verilemez.", hata.Message);
        Assert.Equal(0, BekleyenSayisi());
        using var yeni = _vt.YeniBaglam();   // yeni bağlamdan okununca da emir yok
        Assert.Equal(0, yeni.Emirler.Count(e => e.Yon == EmirYonu.Sat));
    }

    // ================= Pozisyon yetmiyor =================

    [Theory]
    [InlineData("Piyasa")]
    [InlineData("Limit")]
    [InlineData("Stop")]
    public async Task BekleyenSatislarDusulur_FazlasiReddedilir(string tur)
    {
        await PozisyonAl("THYAO", 10);
        _s.Emirler.EmirVer(new LimitEmri(Hesap, V("THYAO"), EmirYonu.Sat, 6, 400m));   // bekler (fiyat 300)

        var hata = await Assert.ThrowsAsync<SatilabilirAdetAsildiException>(() =>
            _s.Emirler.EmirVerAsync(Satis(tur, Hesap, V("THYAO"), 5)));

        Assert.Equal("En fazla 4 adet satabilirsiniz (6 adet bekleyen satış emrinde).", hata.Message);
        Assert.Equal((4m, 6m, 10m, 5m), (hata.SatilabilirAdet, hata.BekleyenSatisAdedi, hata.MevcutAdet, hata.IstenenAdet));
        Assert.Equal(1, BekleyenSayisi());
    }

    [Fact]
    public async Task SatilabilirAdetKadar_KabulEdilir_SonrakiSifir()
    {
        await PozisyonAl("THYAO", 10);
        _s.Emirler.EmirVer(new LimitEmri(Hesap, V("THYAO"), EmirYonu.Sat, 6, 400m));

        _s.Emirler.EmirVer(new StopEmri(Hesap, V("THYAO"), EmirYonu.Sat, 4, 280m));   // tam sığar

        var hata = Assert.Throws<SatilabilirAdetAsildiException>(() =>
            _s.Emirler.EmirVer(new StopEmri(Hesap, V("THYAO"), EmirYonu.Sat, 1, 270m)));
        Assert.Equal("En fazla 0 adet satabilirsiniz (10 adet bekleyen satış emrinde).", hata.Message);
    }

    [Fact]
    public async Task PozisyonVarBekleyenYok_MesajdaSifirBekleyenYazar()
    {
        await PozisyonAl("THYAO", 3);

        var hata = Assert.Throws<SatilabilirAdetAsildiException>(() =>
            _s.Emirler.EmirVer(new PiyasaEmri(Hesap, V("THYAO"), EmirYonu.Sat, 5)));

        Assert.Equal("En fazla 3 adet satabilirsiniz (0 adet bekleyen satış emrinde).", hata.Message);
    }

    [Fact]
    public async Task IptalEdilenSatis_BaskaVarlik_VeAlisEmri_Sayilmaz()
    {
        await PozisyonAl("THYAO", 10);
        await PozisyonAl("GARAN", 10);
        var iptal = _s.Emirler.EmirVer(new LimitEmri(Hesap, V("THYAO"), EmirYonu.Sat, 8, 400m));
        _s.Emirler.IptalEt(iptal.Id);
        _s.Emirler.EmirVer(new LimitEmri(Hesap, V("GARAN"), EmirYonu.Sat, 10, 200m));    // başka varlık
        _s.Emirler.EmirVer(new LimitEmri(Hesap, V("THYAO"), EmirYonu.Al, 50, 100m));    // alış

        var s = _s.Emirler.SatilabilirAdetler(Hesap)["THYAO"];

        Assert.Equal((10m, 0m, 10m), (s.PozisyonAdedi, s.BekleyenSatisAdedi, s.Adet));
        _s.Emirler.EmirVer(new StopEmri(Hesap, V("THYAO"), EmirYonu.Sat, 10, 280m));     // hepsi satılabilir
    }

    [Fact]
    public async Task BaskaSimulasyonunBekleyenSatisi_Sayilmaz()
    {
        await PozisyonAl("THYAO", 10);
        int baskaId = _s.Hesaplar.Olustur("Simülasyon 2").Id;
        _s.Hesaplar.ParaYatir(baskaId, 100_000m);
        _s.Emirler.EmirVer(new PiyasaEmri(_s.Hesaplar.Getir(baskaId), V("THYAO"), EmirYonu.Al, 10));
        await _s.Emirler.BekleyenleriIsleAsync();
        _s.Emirler.EmirVer(new LimitEmri(_s.Hesaplar.Getir(baskaId), V("THYAO"), EmirYonu.Sat, 10, 400m));

        Assert.Equal(10m, _s.Emirler.SatilabilirAdetler(Hesap)["THYAO"].Adet);
    }

    [Fact]
    public void AlisEmri_KontroldenEtkilenmez()
    {
        _s.Emirler.EmirVer(new LimitEmri(Hesap, V("THYAO"), EmirYonu.Al, 10, 250m));
        Assert.Equal(1, BekleyenSayisi());
    }

    // ================= Asistan taslağı =================

    /// <summary>
    /// Asistanın taslağı onaylanınca arayüz formu doldurur, "Emir ver" de EmirServisi.EmirVerAsync'i çağırır.
    /// Kontrol iş katmanında olduğu için taslaktan gelen emir de ayrı bir kod olmadan aynı mesajla reddedilir.
    /// </summary>
    [Fact]
    public async Task AsistanTaslagi_AyniKontroldenGecer_Reddedilir()
    {
        var taslaklar = new DogalDilEmirServisi(new SahteYapayZekaServisi(), _ =>
            Task.FromResult<EmirOrtami?>(EmirOrtami.Olustur(_s.Hesaplar, _s.Varliklar, _s.Emirler, _hesapId)));

        var sonuc = await taslaklar.TaslakOlusturAsync("THYAO 280'in altına düşerse 10 adet sat");
        var taslak = Assert.IsType<EmirTaslagi>(sonuc.Taslak);
        Assert.Equal((EmirYonu.Sat, EmirTuru.Stop, 10m), (taslak.Yon, taslak.Tur, taslak.Adet));

        var emir = taslak.EmirOlustur(Hesap, V(taslak.Sembol));   // arayüzün "Onayla, formu doldur" + "Emir ver" yolu
        var hata = await Assert.ThrowsAsync<SatilabilirAdetAsildiException>(() => _s.Emirler.EmirVerAsync(emir));

        Assert.Equal("THYAO pozisyonunuz yok, satış emri verilemez.", hata.Message);
        Assert.Equal(0, BekleyenSayisi());
    }

    // ================= Eski kayıtlar: yalnızca listele =================

    [Fact]
    public async Task KuralaUymayanBekleyenSatislar_Listelenir_IptalEdilmez()
    {
        await PozisyonAl("THYAO", 10);
        // Kural gelmeden önce kaydedilmiş gibi: kontrolü atlayıp doğrudan depoya yaz.
        var depo = new EmirDeposu(_baglam);
        var uygun = new LimitEmri(Hesap, V("THYAO"), EmirYonu.Sat, 6, 400m);
        var fazla = new StopEmri(Hesap, V("THYAO"), EmirYonu.Sat, 6, 280m);              // 10 − 6 = 4 kalırdı
        var pozisyonsuz = new StopEmri(Hesap, V("GARAN"), EmirYonu.Sat, 10, 120m);       // GARAN pozisyonu yok
        foreach (var e in new Emir[] { uygun, fazla, pozisyonsuz })
        {
            depo.Ekle(e);
            _baglam.SaveChanges();
        }

        var liste = _s.Emirler.KuralaUymayanSatislar();

        Assert.Equal(new[] { fazla.Id, pozisyonsuz.Id }, liste.Select(u => u.Emir.Id).Order());
        var f = liste.Single(u => u.Emir.Id == fazla.Id);
        Assert.Equal((10m, 6m, 4m), (f.PozisyonAdedi, f.OncekiBekleyenSatis, f.Satilabilir));
        Assert.Equal(0m, liste.Single(u => u.Emir.Id == pozisyonsuz.Id).PozisyonAdedi);
        Assert.Equal(3, BekleyenSayisi());   // hiçbiri iptal edilmedi
    }
}
