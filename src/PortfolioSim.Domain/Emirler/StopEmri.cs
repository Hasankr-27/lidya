using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Domain.Emirler;

/// <summary>
/// Stop emri. Satışta fiyat stopun altına (veya eşitine) düşünce (zarar kes),
/// alışta stopun üstüne (veya eşitine) çıkınca gerçekleşir.
/// </summary>
public class StopEmri : Emir
{
    public decimal StopFiyati { get; private set; }

    protected StopEmri()
    {
    }

    public StopEmri(Hesap hesap, Varlik varlik, EmirYonu yon, decimal adet, decimal stopFiyati)
        : base(hesap, varlik, yon, adet)
    {
        if (stopFiyati <= 0)
            throw new GecersizEmirException("Stop fiyatı sıfırdan büyük olmalı.");
        StopFiyati = stopFiyati;
    }

    public override bool KosulSaglandiMi(decimal guncelFiyat) =>
        Yon == EmirYonu.Satis
            ? guncelFiyat <= StopFiyati
            : guncelFiyat >= StopFiyati;
}
