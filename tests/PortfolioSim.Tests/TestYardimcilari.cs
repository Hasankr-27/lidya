using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>Testlerde fiyatı elle belirlemek için sahte fiyat sağlayıcı (IFiyatSaglayici'nin bir uygulaması daha).</summary>
public class SahteFiyatSaglayici : IFiyatSaglayici
{
    private readonly Dictionary<string, decimal> _fiyatlar = new();

    public string KaynakAdi => "Sahte";

    public void FiyatBelirle(string sembol, decimal fiyat) => _fiyatlar[sembol] = fiyat;

    public Task<decimal> GuncelFiyatAlAsync(Varlik varlik) => Task.FromResult(_fiyatlar[varlik.Sembol]);
}

/// <summary>Hep hata veren sağlayıcı: BilesikFiyatSaglayici'nin yedeğe düşmesini test etmek için.</summary>
public class HataliFiyatSaglayici : IFiyatSaglayici
{
    public string KaynakAdi => "Hatalı";

    public Task<decimal> GuncelFiyatAlAsync(Varlik varlik) => throw new HttpRequestException("Bağlantı kurulamadı");
}

/// <summary>Testlerde sık kullanılan nesneler.</summary>
public static class Ornek
{
    public static Varlik Thyao() => new("THYAO", "Türk Hava Yolları", VarlikTuru.Hisse, Piyasa.BIST, ParaBirimi.TRY);

    public static Varlik Aapl() => new("AAPL", "Apple", VarlikTuru.Hisse, Piyasa.ABD, ParaBirimi.USD);

    public static Varlik Msft() => new("MSFT", "Microsoft", VarlikTuru.Hisse, Piyasa.ABD, ParaBirimi.USD);

    public static Hesap TryHesap(decimal bakiye)
    {
        var hesap = new Hesap("Test Hesabı");
        if (bakiye > 0)
            hesap.ParaYatir(bakiye);
        return hesap;
    }

    /// <summary>1 USD = 40 TL sabit kur.</summary>
    public static SabitKurServisi Kur(decimal usdTry = 40m) =>
        new(new Dictionary<ParaBirimi, decimal> { [ParaBirimi.USD] = usdTry });
}
