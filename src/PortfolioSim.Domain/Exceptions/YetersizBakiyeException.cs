namespace PortfolioSim.Domain.Exceptions;

/// <summary>Hesapta istenen işlem için yeterli para olmadığında fırlatılır.</summary>
public class YetersizBakiyeException : Exception
{
    public decimal MevcutBakiye { get; }
    public decimal GerekenTutar { get; }

    public YetersizBakiyeException(decimal mevcutBakiye, decimal gerekenTutar)
        : base($"Yetersiz bakiye. Mevcut: {mevcutBakiye:N2} TL, gereken: {gerekenTutar:N2} TL.")
    {
        MevcutBakiye = mevcutBakiye;
        GerekenTutar = gerekenTutar;
    }
}
