using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Domain.Emirler;

/// <summary>
/// Limit emri: alışta fiyat limite veya altına inince, satışta limite veya üstüne çıkınca gerçekleşir.
/// </summary>
public class LimitEmri : Emir
{
    /// <summary>Limit fiyatı, varlığın para biriminde.</summary>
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

    public override string? KuralIhlali() =>
        base.KuralIhlali() ?? (LimitFiyati <= 0 ? "Limit fiyatı sıfırdan büyük olmalı." : null);

    public override decimal? BelirlenenFiyat => LimitFiyati;

    public override bool KosulSaglandiMi(decimal guncelFiyat) =>
        Yon == EmirYonu.Al
            ? guncelFiyat <= LimitFiyati
            : guncelFiyat >= LimitFiyati;
}
