using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Domain.Exceptions;

/// <summary>Kur servisinde istenen para biriminin kuru tanımlı değilse fırlatılır.</summary>
public class KurBulunamadiException : PortfoySimException
{
    public ParaBirimi ParaBirimi { get; }

    public KurBulunamadiException(ParaBirimi paraBirimi)
        : base($"{paraBirimi} için kur bilgisi bulunamadı.")
    {
        ParaBirimi = paraBirimi;
    }
}
