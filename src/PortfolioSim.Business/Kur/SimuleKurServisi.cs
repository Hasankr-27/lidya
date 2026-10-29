using PortfolioSim.Business.Fiyat;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Business.Kur;

/// <summary>
/// Kurları simüle piyasadaki döviz çiftlerinden (USDTRY, EURTRY...) okur. Böylece ekranda görünen
/// USDTRY fiyatı ile çeviride kullanılan kur her zaman aynıdır.
/// </summary>
public class SimuleKurServisi : KurServisiTemel
{
    private readonly SimuleFiyatSaglayici _piyasa;

    public SimuleKurServisi(SimuleFiyatSaglayici piyasa)
    {
        _piyasa = piyasa;
    }

    protected override decimal TlKuruGetir(ParaBirimi paraBirimi)
    {
        try
        {
            return _piyasa.MevcutFiyat($"{paraBirimi}TRY");
        }
        catch (FiyatAlinamadiException)
        {
            throw new KurBulunamadiException(paraBirimi);
        }
    }
}
