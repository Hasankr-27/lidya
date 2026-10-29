using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Business.Motor;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>Bir emirdeki hatanın diğer emirleri durdurmadığını doğrular.</summary>
public class HataYonetimiTestleri
{
    [Fact]
    public async Task KatalogDisiSembol_DigerEmirleriDurdurmaz()
    {
        var hesap = Ornek.TryHesap(10_000m);
        var bilinmeyen = new Varlik("XYZ", "Katalogda olmayan", VarlikTuru.Hisse, Piyasa.BIST, ParaBirimi.TRY);
        var thyao = Ornek.Thyao();
        var motor = new EmirMotoru(new SimuleFiyatSaglayici(seed: 1), Ornek.Kur());

        var hataliEmir = new PiyasaEmri(hesap, bilinmeyen, EmirYonu.Al, 1);
        var saglamEmir = new PiyasaEmri(hesap, thyao, EmirYonu.Al, 1);
        motor.EmirEkle(hataliEmir);
        motor.EmirEkle(saglamEmir);

        var sonuclar = await motor.BekleyenleriIsleAsync();

        Assert.Equal(2, sonuclar.Count);
        var hatali = sonuclar.Single(s => s.Emir == hataliEmir);
        Assert.Equal(IsleyisDurumu.Islenemedi, hatali.Durum);
        Assert.Contains("XYZ", hatali.HataMesaji);
        Assert.Equal(EmirDurumu.Bekliyor, hataliEmir.Durum);   // geçici hata: emir beklemede kalır
        Assert.Equal(IsleyisDurumu.Gerceklesti, sonuclar.Single(s => s.Emir == saglamEmir).Durum);
    }

    [Fact]
    public async Task FiyatSaglayiciHatasi_EmirIslenemediOlurDonguDevamEder()
    {
        var hesap = Ornek.TryHesap(10_000m);
        var motor = new EmirMotoru(new HataliFiyatSaglayici(), Ornek.Kur());
        var emir = new PiyasaEmri(hesap, Ornek.Thyao(), EmirYonu.Al, 1);
        motor.EmirEkle(emir);

        var sonuc = Assert.Single(await motor.BekleyenleriIsleAsync());

        Assert.Equal(IsleyisDurumu.Islenemedi, sonuc.Durum);
        Assert.Contains("Bağlantı kurulamadı", sonuc.HataMesaji);
        Assert.Single(motor.BekleyenEmirler);   // sonraki turda tekrar denenecek
        Assert.Equal(10_000m, hesap.Bakiye);
    }

    [Fact]
    public void KurBulunamazsa_EmirIslenemediOlurHesapDegismez()
    {
        var hesap = Ornek.TryHesap(100_000m);
        var aapl = Ornek.Aapl();   // USD, ama kur servisinde sadece EUR var
        var kurSadeceEur = new SabitKurServisi(new Dictionary<ParaBirimi, decimal> { [ParaBirimi.EUR] = 50m });
        var motor = new EmirMotoru(new SimuleFiyatSaglayici(seed: 1), kurSadeceEur);
        var emir = new PiyasaEmri(hesap, aapl, EmirYonu.Al, 1);
        motor.EmirEkle(emir);

        var sonuc = Assert.Single(motor.FiyatIleIsle(aapl, 200m));

        Assert.Equal(IsleyisDurumu.Islenemedi, sonuc.Durum);
        Assert.Equal(EmirDurumu.Bekliyor, emir.Durum);
        Assert.Equal(100_000m, hesap.Bakiye);
        Assert.Empty(hesap.Pozisyonlar);
    }

    [Fact]
    public void KomisyonSatisTutariniAsarsa_SatisReddedilirPozisyonVeBakiyeDegismez()
    {
        var hesap = Ornek.TryHesap(10_000m);
        var thyao = Ornek.Thyao();
        hesap.AlisUygula(thyao, 10, 2_000m);   // 10 adet, bakiye 8.000

        // Net tutar negatif: 100 TL satış, 150 TL komisyon.
        Assert.Throws<GecersizEmirException>(() => hesap.SatisUygula(thyao, 10, -50m));

        Assert.Equal(10m, hesap.PozisyonBul(thyao)!.Adet);
        Assert.Equal(8_000m, hesap.Bakiye);
    }

    [Fact]
    public void HisseIcinKesirliAdet_GecersizEmirException_DovizIcinSerbest()
    {
        var hesap = Ornek.TryHesap(10_000m);

        Assert.Throws<GecersizEmirException>(() => new PiyasaEmri(hesap, Ornek.Thyao(), EmirYonu.Al, 1.5m));   // BIST
        Assert.Throws<GecersizEmirException>(() => new LimitEmri(hesap, Ornek.Aapl(), EmirYonu.Al, 0.25m, 100m)); // ABD

        var usdTry = new Varlik("USDTRY", "ABD Doları / Türk Lirası", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY);
        var dovizEmri = new PiyasaEmri(hesap, usdTry, EmirYonu.Al, 150.5m);
        Assert.Equal(150.5m, dovizEmri.Adet);
    }
}
