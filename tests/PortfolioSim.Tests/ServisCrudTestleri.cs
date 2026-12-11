using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>Servislerin ekle/listele/güncelle/sil işlemlerini bellekteki SQLite ile doğrular.</summary>
public class ServisCrudTestleri
{
    [Fact]
    public void Hesap_OlusturListeleGuncelleSil_VeritabaninaYansir()
    {
        using var vt = new BellekVeriTabani();
        int hesapId;

        using (var baglam = vt.YeniBaglam())
        {
            var servis = new TestServisleri(baglam).Hesaplar;
            var hesap = servis.Olustur("Birikim");
            hesapId = hesap.Id;
            servis.ParaYatir(hesapId, 5_000m);
            servis.ParaCek(hesapId, 1_000m);
            servis.AdDegistir(hesapId, "Birikim Hesabı");
            servis.Olustur("Yedek");   // son kalan simülasyon silinemez; silme için ikinci bir hesap gerekir
        }

        using (var baglam = vt.YeniBaglam())   // "uygulamayı yeniden açtık"
        {
            var servis = new TestServisleri(baglam).Hesaplar;
            Assert.Equal(2, servis.Listele().Count);
            var hesap = servis.Getir(hesapId);
            Assert.Equal("Birikim Hesabı", hesap.Ad);
            Assert.Equal(4_000m, hesap.Bakiye);
            Assert.Equal(ParaBirimi.TRY, hesap.ParaBirimi);

            servis.Sil(hesapId);
            Assert.Equal("Yedek", Assert.Single(servis.Listele()).Ad);
            Assert.Throws<KayitBulunamadiException>(() => servis.Getir(hesapId));
        }
    }

    [Fact]
    public void Hesap_YetersizBakiyedeParaCekmeKaydedilmez()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Hesaplar;
        var hesap = servis.Olustur("Küçük");
        servis.ParaYatir(hesap.Id, 100m);

        Assert.Throws<YetersizBakiyeException>(() => servis.ParaCek(hesap.Id, 500m));

        using var yeniBaglam = vt.YeniBaglam();
        Assert.Equal(100m, new TestServisleri(yeniBaglam).Hesaplar.Getir(hesap.Id).Bakiye);
    }

    [Fact]
    public void Varlik_EkleGetirGuncelleSil_AyniSembolIkinciKezEklenemez()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Varliklar;

        servis.Ekle(Ornek.Aapl());
        Assert.Throws<IslemReddedildiException>(() => servis.Ekle(Ornek.Aapl()));

        servis.AdDegistir("aapl", "Apple Inc.");   // sembol büyük/küçük harf duyarsız
        Assert.Equal("Apple Inc.", servis.SembolIleGetir("AAPL").Ad);

        servis.Sil("AAPL");
        Assert.False(servis.SembolVarMi("AAPL"));
    }

    [Fact]
    public void Varlik_EmirdeKullaniliyorsaSilinemez()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var s = new TestServisleri(baglam);
        var thyao = s.Varliklar.Ekle(Ornek.Thyao());
        var hesap = s.Hesaplar.Olustur("Ali");
        s.Emirler.EmirVer(new LimitEmri(hesap, thyao, EmirYonu.Al, 1, 100m));

        Assert.Throws<IslemReddedildiException>(() => s.Varliklar.Sil("THYAO"));

        using var yeniBaglam = vt.YeniBaglam();
        Assert.True(new TestServisleri(yeniBaglam).Varliklar.SembolVarMi("THYAO"));
    }

    [Fact]
    public void Emir_VerListeleIptalEtSil()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var s = new TestServisleri(baglam);
        var thyao = s.Varliklar.Ekle(Ornek.Thyao());
        var hesap = s.Hesaplar.Olustur("Ali");

        var emir = s.Emirler.EmirVer(new LimitEmri(hesap, thyao, EmirYonu.Al, 5, 150m));
        Assert.Single(s.Emirler.BekleyenleriListele());

        s.Emirler.IptalEt(emir.Id);
        Assert.Empty(s.Emirler.BekleyenleriListele());
        Assert.Equal(EmirDurumu.IptalEdildi, Assert.Single(s.Emirler.HesabinEmirleri(hesap.Id)).Durum);
        Assert.Throws<GecersizEmirException>(() => s.Emirler.IptalEt(emir.Id));   // iki kez iptal edilemez

        s.Emirler.Sil(emir.Id);
        Assert.Empty(s.Emirler.HesabinEmirleri(hesap.Id));
    }

    [Fact]
    public void KullaniciIptali_NedeniKalicidir()
    {
        using var vt = new BellekVeriTabani();
        int emirId;
        using (var baglam = vt.YeniBaglam())
        {
            var s = new TestServisleri(baglam);
            var thyao = s.Varliklar.Ekle(Ornek.Thyao());
            var hesap = s.Hesaplar.Olustur("Ali");
            emirId = s.Emirler.EmirVer(new LimitEmri(hesap, thyao, EmirYonu.Al, 5, 150m)).Id;
            s.Emirler.IptalEt(emirId);
        }

        using (var baglam = vt.YeniBaglam())
        {
            var emir = new TestServisleri(baglam).Emirler.Getir(emirId);
            Assert.Equal(EmirDurumu.IptalEdildi, emir.Durum);
            Assert.Equal("Kullanıcı iptal etti", emir.IptalNedeni);
        }
    }

    [Fact]
    public async Task GerceklesmisEmir_IptalEdilemez()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("THYAO", 100m);
        var s = new TestServisleri(baglam, new PortfolioSim.Business.Motor.EmirMotoru(fiyatlar, Ornek.Kur()));
        var thyao = s.Varliklar.Ekle(Ornek.Thyao());
        var hesap = s.Hesaplar.Olustur("Ali");
        s.Hesaplar.ParaYatir(hesap.Id, 10_000m);
        var emir = s.Emirler.EmirVer(new PiyasaEmri(hesap, thyao, EmirYonu.Al, 5));
        await s.Emirler.BekleyenleriIsleAsync();

        Assert.Throws<GecersizEmirException>(() => s.Emirler.IptalEt(emir.Id));
        Assert.Equal(EmirDurumu.Gerceklesti, s.Emirler.Getir(emir.Id).Durum);
    }
}
