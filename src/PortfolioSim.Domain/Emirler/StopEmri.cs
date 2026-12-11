using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Domain.Emirler;

/// <summary>
/// Stop emri: satışta fiyat stopa veya altına düşünce (zarar kes), alışta stopa veya üstüne çıkınca gerçekleşir.
/// </summary>
public class StopEmri : Emir
{
    /// <summary>Stop fiyatı, varlığın para biriminde.</summary>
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

    public override string? KuralIhlali() =>
        base.KuralIhlali() ?? (StopFiyati <= 0 ? "Stop fiyatı sıfırdan büyük olmalı." : null);

    public override decimal? BelirlenenFiyat => StopFiyati;

    public override bool KosulSaglandiMi(decimal guncelFiyat) =>
        Yon == EmirYonu.Sat
            ? guncelFiyat <= StopFiyati
            : guncelFiyat >= StopFiyati;
}
