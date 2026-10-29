using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Motor;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

public class EmirMotoruTestleri
{
    private static EmirMotoru YeniMotor(decimal komisyonOrani = 0m) =>
        new(new SimuleFiyatSaglayici(seed: 1), Ornek.Kur(), komisyonOrani);

    /// <summary>Hesaba 10 adet THYAO'yu 200 TL'den (toplam 2.000 TL) alır.</summary>
    private static void ElimizdeOn(EmirMotoru motor, Hesap hesap, Varlik thyao)
    {
        motor.EmirEkle(new PiyasaEmri(hesap, thyao, EmirYonu.Al, 10));
        motor.FiyatIleIsle(thyao, 200m);
    }

    [Fact]
    public void LimitAlis_FiyatLimitinAltinaInince_Gerceklesir()
    {
        var hesap = Ornek.TryHesap(10_000m);
        var thyao = Ornek.Thyao();
        var emir = new LimitEmri(hesap, thyao, EmirYonu.Al, 10, 185m);
        var motor = YeniMotor();
        motor.EmirEkle(emir);

        motor.FiyatIleIsle(thyao, 190m);   // limitin üstünde: beklemeli
        Assert.Equal(EmirDurumu.Bekliyor, emir.Durum);

        motor.FiyatIleIsle(thyao, 184m);   // limitin altına indi: gerçekleşmeli
        Assert.Equal(EmirDurumu.Gerceklesti, emir.Durum);
        Assert.Equal(10_000m - 1_840m, hesap.Bakiye);
        Assert.Equal(10m, hesap.PozisyonBul(thyao)!.Adet);
    }

    [Fact]
    public void LimitSatis_FiyatLimitinUstuneCikinca_Gerceklesir()
    {
        var hesap = Ornek.TryHesap(10_000m);
        var thyao = Ornek.Thyao();
        var motor = YeniMotor();
        ElimizdeOn(motor, hesap, thyao);

        var satis = new LimitEmri(hesap, thyao, EmirYonu.Sat, 10, 220m);
        motor.EmirEkle(satis);

        motor.FiyatIleIsle(thyao, 210m);   // limitin altında: beklemeli
        Assert.Equal(EmirDurumu.Bekliyor, satis.Durum);

        motor.FiyatIleIsle(thyao, 225m);   // limitin üstüne çıktı: gerçekleşmeli
        Assert.Equal(EmirDurumu.Gerceklesti, satis.Durum);
        Assert.Equal(10_000m - 2_000m + 2_250m, hesap.Bakiye);
        Assert.Null(hesap.PozisyonBul(thyao));   // hepsi satıldı, pozisyon kapandı
    }

    [Fact]
    public void StopSatis_FiyatStopunAltinaDusunce_Gerceklesir()
    {
        var hesap = Ornek.TryHesap(10_000m);
        var thyao = Ornek.Thyao();
        var motor = YeniMotor();
        ElimizdeOn(motor, hesap, thyao);

        var stop = new StopEmri(hesap, thyao, EmirYonu.Sat, 10, 190m);
        motor.EmirEkle(stop);

        motor.FiyatIleIsle(thyao, 195m);   // stopun üstünde: beklemeli
        Assert.Equal(EmirDurumu.Bekliyor, stop.Durum);

        motor.FiyatIleIsle(thyao, 189m);   // stopun altına düştü: zarar kes
        Assert.Equal(EmirDurumu.Gerceklesti, stop.Durum);
        Assert.Equal(10_000m - 2_000m + 1_890m, hesap.Bakiye);
    }

    [Fact]
    public void PiyasaEmri_IlkFiyattaGerceklesir_KomisyonDusulur()
    {
        var hesap = Ornek.TryHesap(10_000m);
        var thyao = Ornek.Thyao();
        var emir = new PiyasaEmri(hesap, thyao, EmirYonu.Al, 5);
        var motor = YeniMotor(komisyonOrani: 0.001m);   // binde 1
        motor.EmirEkle(emir);

        var sonuc = Assert.Single(motor.FiyatIleIsle(thyao, 200m));

        Assert.Equal(EmirDurumu.Gerceklesti, emir.Durum);
        Assert.Equal(IsleyisDurumu.Gerceklesti, sonuc.Durum);
        var islem = sonuc.Islem!;
        Assert.Equal(1_000m, islem.Tutar);
        Assert.Equal(1m, islem.Komisyon);
        Assert.Equal(10_000m - 1_001m, hesap.Bakiye);
    }

    [Fact]
    public void YetersizBakiye_HesapExceptionFirlatir_MotorEmriIptalEder()
    {
        // Hesap seviyesinde: exception fırlar, bakiye değişmez.
        var hesap = Ornek.TryHesap(100m);
        var hata = Assert.Throws<YetersizBakiyeException>(() => hesap.ParaCek(150m));
        Assert.Equal(100m, hata.MevcutBakiye);
        Assert.Equal(150m, hata.GerekenTutar);
        Assert.Equal(100m, hesap.Bakiye);

        // Motor seviyesinde: emir iptal edilir, işlem oluşmaz, nedeni uyarılara yazılır.
        var thyao = Ornek.Thyao();
        var emir = new PiyasaEmri(hesap, thyao, EmirYonu.Al, 10);   // 2.000 TL gerekir
        var motor = YeniMotor();
        motor.EmirEkle(emir);

        var sonuc = Assert.Single(motor.FiyatIleIsle(thyao, 200m));

        Assert.Equal(IsleyisDurumu.IptalEdildi, sonuc.Durum);
        Assert.Null(sonuc.Islem);
        Assert.NotNull(sonuc.HataMesaji);
        Assert.Equal(EmirDurumu.IptalEdildi, emir.Durum);
        Assert.Equal(100m, hesap.Bakiye);
    }

    [Fact]
    public void YetersizPozisyon_EldekindenFazlaSatilamaz()
    {
        var hesap = Ornek.TryHesap(10_000m);
        var thyao = Ornek.Thyao();
        var motor = YeniMotor();
        ElimizdeOn(motor, hesap, thyao);

        // Hesap seviyesinde: 10 adet varken 15 satılamaz, hiçbir şey değişmez.
        var hata = Assert.Throws<YetersizPozisyonException>(() => hesap.SatisUygula(thyao, 15, 3_000m));
        Assert.Equal(10m, hata.MevcutAdet);
        Assert.Equal(10m, hesap.PozisyonBul(thyao)!.Adet);
        Assert.Equal(8_000m, hesap.Bakiye);

        // Motor seviyesinde: hiç pozisyon olmayan varlıkta satış emri iptal edilir.
        var aapl = Ornek.Aapl();
        var satis = new PiyasaEmri(hesap, aapl, EmirYonu.Sat, 1);
        motor.EmirEkle(satis);
        motor.FiyatIleIsle(aapl, 200m);

        Assert.Equal(EmirDurumu.IptalEdildi, satis.Durum);
        Assert.Equal(8_000m, hesap.Bakiye);
    }

    [Fact]
    public void AbdHissesiAlirken_UsdTutarHesapParaBirimineCevrilir()
    {
        var hesap = Ornek.TryHesap(100_000m);   // TRY hesap
        var aapl = Ornek.Aapl();                 // USD ile fiyatlanır
        var emir = new LimitEmri(hesap, aapl, EmirYonu.Al, 10, 200m);
        var motor = new EmirMotoru(new SimuleFiyatSaglayici(seed: 1), Ornek.Kur(usdTry: 40m));
        motor.EmirEkle(emir);

        var islem = Assert.Single(motor.FiyatIleIsle(aapl, 190m)).Islem!;

        // 10 adet × 190 USD × 40 TL = 76.000 TL
        Assert.Equal(190m, islem.Fiyat);          // fiyat USD olarak saklanır
        Assert.Equal(76_000m, islem.Tutar);       // tutar TRY olarak
        Assert.Equal(24_000m, hesap.Bakiye);
        Assert.Equal(7_600m, hesap.PozisyonBul(aapl)!.OrtalamaMaliyet);   // birim maliyet TL cinsinden
    }

    [Fact]
    public void SonuclanmisEmir_IptalEdilemezVeTekrarGerceklesmez()
    {
        var emir = new PiyasaEmri(Ornek.TryHesap(1_000m), Ornek.Thyao(), EmirYonu.Al, 1);
        emir.Gerceklestir();

        Assert.Throws<GecersizEmirException>(() => emir.IptalEt());
        Assert.Throws<GecersizEmirException>(() => emir.Gerceklestir());
    }

    [Fact]
    public void SifirAdetliEmir_Olusturulamaz()
    {
        Assert.Throws<GecersizEmirException>(() =>
            new PiyasaEmri(Ornek.TryHesap(1_000m), Ornek.Thyao(), EmirYonu.Al, 0));
    }
}
