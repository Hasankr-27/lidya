using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Domain.Exceptions;

/// <summary>
/// Yapay zeka servisinden cevap alınamadığında fırlatılır (anahtar yok, ağ hatası, 429, zaman aşımı, bozuk yanıt...).
/// GeminiServisi bu hatayı kendi içinde yakalar ve çevrimdışı yedeğe düşer; kullanıcı hata penceresi görmez.
/// <see cref="Tur"/>, arayüzün kısa sebebi ("429 kota", "zaman aşımı"...) seçmesi içindir.
/// </summary>
public class YapayZekaYanitiAlinamadiException : PortfoySimException
{
    public YapayZekaYanitiAlinamadiException(YapayZekaHataTuru tur, string neden, Exception? icHata = null) : base(neden, icHata)
    {
        Tur = tur;
    }

    /// <summary>Hatanın türü.</summary>
    public YapayZekaHataTuru Tur { get; }
}
