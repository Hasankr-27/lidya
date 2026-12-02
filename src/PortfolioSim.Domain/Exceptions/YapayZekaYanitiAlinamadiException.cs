namespace PortfolioSim.Domain.Exceptions;

/// <summary>
/// Yapay zeka servisinden cevap alınamadığında fırlatılır (anahtar yok, ağ hatası, 429, zaman aşımı, bozuk yanıt...).
/// GeminiServisi bu hatayı kendi içinde yakalar ve çevrimdışı yedeğe düşer; kullanıcı hata penceresi görmez.
/// </summary>
public class YapayZekaYanitiAlinamadiException : PortfoySimException
{
    public YapayZekaYanitiAlinamadiException(string neden, Exception? icHata = null) : base(neden, icHata)
    {
    }
}
