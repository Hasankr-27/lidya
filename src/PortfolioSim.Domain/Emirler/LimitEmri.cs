using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Domain.Emirler;

/// <summary>
/// Limit emri. Alışta fiyat limitin altına (veya eşitine) inince, satışta limitin üstüne (veya eşitine) çıkınca gerçekleşir.
/// </summary>
public class LimitEmri : Emir
{
    public decimal LimitFiyati { get; private set; }

    protected LimitEmri()
    {
    }

    public LimitEmri(Hesap hesap, Varlik varlik, EmirYonu yon, decimal adet, decimal limitFiyati)
        : base(hesap, varlik, yon, adet)
    {
        if (limitFiyati <= 0)
            throw new GecersizEmirException("Limit fiyatı sıfırdan büyük olmalı.");
        LimitFiyati = limitFiyati;
    }

    public override bool KosulSaglandiMi(decimal guncelFiyat) =>
        Yon == EmirYonu.Alis
            ? guncelFiyat <= LimitFiyati
            : guncelFiyat >= LimitFiyati;
}
