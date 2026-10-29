using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Domain.Emirler;

/// <summary>Piyasa emri: koşul her zaman doğrudur, ilk fiyatta gerçekleşir.</summary>
public class PiyasaEmri : Emir
{
    protected PiyasaEmri()
    {
    }

    public PiyasaEmri(Hesap hesap, Varlik varlik, EmirYonu yon, decimal adet)
        : base(hesap, varlik, yon, adet)
    {
    }

    public override bool KosulSaglandiMi(decimal guncelFiyat) => true;
}
