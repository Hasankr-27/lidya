using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Motor;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

public class EmirMotoruTestleri
{
    // Her testte aynı kurulumu tekrarlamamak için küçük yardımcılar.
    private static Varlik YeniVarlik(decimal fiyat = 200m) =>
        new("THYAO", "Türk Hava Yolları", VarlikTuru.Hisse, fiyat);

    [Fact]
    public void LimitAlis_FiyatLimitinAltinaInince_Gerceklesir()
    {
        var hesap = new Hesap("Ali", 10_000m);
        var varlik = YeniVarlik();
        var emir = new LimitEmri(hesap, varlik, EmirYonu.Alis, 10, 185m);
        var motor = new EmirMotoru();
        motor.EmirEkle(emir);

        motor.FiyatIleIsle(varlik, 190m);   // limitin üstünde: gerçekleşmemeli
        Assert.Equal(EmirDurumu.Bekliyor, emir.Durum);

        motor.FiyatIleIsle(varlik, 184m);   // limitin altında: gerçekleşmeli
        Assert.Equal(EmirDurumu.Gerceklesti, emir.Durum);
        Assert.Equal(10_000m - 10 * 184m, hesap.Bakiye);
        Assert.Equal(10m, hesap.PozisyonBul(varlik)!.Adet);
    }

    [Fact]
    public void LimitSatis_FiyatLimitinUstuneCikinca_Gerceklesir()
    {
        var hesap = new Hesap("Ali", 10_000m);
        var varlik = YeniVarlik();
        var motor = new EmirMotoru();

        // Önce eldeki pozisyonu oluştur: 10 adet 200 TL'den alış.
        motor.EmirEkle(new PiyasaEmri(hesap, varlik, EmirYonu.Alis, 10));
        motor.FiyatIleIsle(varlik, 200m);

        var satis = new LimitEmri(hesap, varlik, EmirYonu.Satis, 10, 220m);
        motor.EmirEkle(satis);

        motor.FiyatIleIsle(varlik, 210m);   // limitin altında: gerçekleşmemeli
        Assert.Equal(EmirDurumu.Bekliyor, satis.Durum);

        motor.FiyatIleIsle(varlik, 225m);   // limitin üstünde: gerçekleşmeli
        Assert.Equal(EmirDurumu.Gerceklesti, satis.Durum);
        Assert.Equal(10_000m - 2_000m + 2_250m, hesap.Bakiye);
        Assert.Null(hesap.PozisyonBul(varlik));
    }

    [Fact]
    public void StopSatis_FiyatStopunAltinaDusunce_Gerceklesir()
    {
        var hesap = new Hesap("Ali", 10_000m);
        var varlik = YeniVarlik();
        var motor = new EmirMotoru();

        motor.EmirEkle(new PiyasaEmri(hesap, varlik, EmirYonu.Alis, 10));
        motor.FiyatIleIsle(varlik, 200m);

        var stop = new StopEmri(hesap, varlik, EmirYonu.Satis, 10, 190m);
        motor.EmirEkle(stop);

        motor.FiyatIleIsle(varlik, 195m);   // stopun üstünde: gerçekleşmemeli
        Assert.Equal(EmirDurumu.Bekliyor, stop.Durum);

        motor.FiyatIleIsle(varlik, 189m);   // stopun altına düştü: zarar kes
        Assert.Equal(EmirDurumu.Gerceklesti, stop.Durum);
        Assert.Equal(10_000m - 2_000m + 1_890m, hesap.Bakiye);
    }

    [Fact]
    public void PiyasaEmri_HemenGerceklesir()
    {
        var hesap = new Hesap("Ali", 10_000m);
        var varlik = YeniVarlik();
        var emir = new PiyasaEmri(hesap, varlik, EmirYonu.Alis, 5);
        var motor = new EmirMotoru();
        motor.EmirEkle(emir);

        var islemler = motor.FiyatIleIsle(varlik, 200m);

        Assert.Equal(EmirDurumu.Gerceklesti, emir.Durum);
        Assert.Single(islemler);
        Assert.Equal(1_000m, islemler[0].Tutar);
        Assert.Equal(9_000m, hesap.Bakiye);
    }

    [Fact]
    public void Hesap_ParaCek_YetersizBakiyedeExceptionFirlatir()
    {
        var hesap = new Hesap("Ali", 100m);

        var hata = Assert.Throws<YetersizBakiyeException>(() => hesap.ParaCek(150m));

        Assert.Equal(100m, hata.MevcutBakiye);
        Assert.Equal(150m, hata.GerekenTutar);
        Assert.Equal(100m, hesap.Bakiye);   // başarısız işlem bakiyeyi değiştirmemeli
    }

    [Fact]
    public void Motor_YetersizBakiyeliAlisEmrini_IptalEderVeBakiyeyeDokunmaz()
    {
        var hesap = new Hesap("Ali", 100m);
        var varlik = YeniVarlik();
        var emir = new PiyasaEmri(hesap, varlik, EmirYonu.Alis, 10);   // 2000 TL gerekir
        var motor = new EmirMotoru();
        motor.EmirEkle(emir);

        var islemler = motor.FiyatIleIsle(varlik, 200m);

        Assert.Empty(islemler);
        Assert.Equal(EmirDurumu.IptalEdildi, emir.Durum);
        Assert.Equal(100m, hesap.Bakiye);
        Assert.Single(motor.Uyarilar);
    }

    [Fact]
    public void Emir_SonuclanmisOlanIptalEdilemez()
    {
        var hesap = new Hesap("Ali", 10_000m);
        var emir = new PiyasaEmri(hesap, YeniVarlik(), EmirYonu.Alis, 1);
        emir.Gerceklestir();

        Assert.Throws<GecersizEmirException>(() => emir.IptalEt());
        Assert.Throws<GecersizEmirException>(() => emir.Gerceklestir());
    }

    [Fact]
    public void SimuleFiyatSaglayici_AyniSeedAyniFiyatDizisiniUretir()
    {
        var baslangic = new Dictionary<string, decimal> { ["THYAO"] = 200m };
        var a = new SimuleFiyatSaglayici(baslangic, seed: 42);
        var b = new SimuleFiyatSaglayici(baslangic, seed: 42);

        for (int i = 0; i < 20; i++)
            Assert.Equal(a.SonrakiFiyat("THYAO"), b.SonrakiFiyat("THYAO"));
    }
}
