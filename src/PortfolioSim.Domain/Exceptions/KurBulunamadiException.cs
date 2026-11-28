using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Domain.Exceptions;

/// <summary>
/// İstenen para biriminin kuru bulunamadığında fırlatılır (tanımlı değil, ağ hatası, zaman aşımı, bozuk yanıt...).
/// Asıl hata varsa InnerException olarak saklanır.
/// </summary>
public class KurBulunamadiException : PortfoySimException
{
    public ParaBirimi ParaBirimi { get; }

    public KurBulunamadiException(ParaBirimi paraBirimi, string? neden = null, Exception? icHata = null)
        : base(neden is null
            ? $"{paraBirimi} için kur bilgisi bulunamadı."
            : $"{paraBirimi} için kur bilgisi bulunamadı: {neden}", icHata)
    {
        ParaBirimi = paraBirimi;
    }
}
