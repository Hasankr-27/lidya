using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Domain.Exceptions;

/// <summary>Hesapta istenen işlem için yeterli para olmadığında fırlatılır.</summary>
public class YetersizBakiyeException : PortfoySimException
{
    public decimal MevcutBakiye { get; }
    public decimal GerekenTutar { get; }
    public ParaBirimi ParaBirimi { get; }

    public YetersizBakiyeException(decimal mevcutBakiye, decimal gerekenTutar, ParaBirimi paraBirimi)
        : base($"Yetersiz bakiye. Mevcut: {mevcutBakiye:N2} {paraBirimi}, gereken: {gerekenTutar:N2} {paraBirimi}.")
    {
        MevcutBakiye = mevcutBakiye;
        GerekenTutar = gerekenTutar;
        ParaBirimi = paraBirimi;
    }
}
