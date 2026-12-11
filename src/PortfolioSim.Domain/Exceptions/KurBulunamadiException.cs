using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Domain.Exceptions;

/// <summary>
/// Kur bulunamadığında fırlatılır (tanımlı değil, ağ hatası, zaman aşımı, bozuk yanıt...).
/// Tek bir para birimiyle ilgiliyse ParaBirimi dolu; kaynağın tamamı alınamadıysa (örn. TCMB XML'i bozuk) null.
/// Asıl hata varsa InnerException olarak saklanır.
/// </summary>
public class KurBulunamadiException : PortfoySimException
{
    public ParaBirimi? ParaBirimi { get; }

    /// <summary>
    /// Önek eklenmemiş ham neden (örn. "TCMB 10 sn içinde yanıt vermedi"). Hata yeniden sarılırken Message yerine
    /// bu kullanılır; yoksa "TCMB kurları alınamadı: TCMB kurları alınamadı: ..." gibi çift önek oluşur.
    /// </summary>
    public string? Neden { get; }

    public KurBulunamadiException(ParaBirimi paraBirimi, string? neden = null, Exception? icHata = null)
        : base(neden is null
            ? $"{paraBirimi} için kur bilgisi bulunamadı."
            : $"{paraBirimi} için kur bilgisi bulunamadı: {neden}", icHata)
    {
        ParaBirimi = paraBirimi;
        Neden = neden;
    }

    /// <summary>Bir kaynağın kurları toptan alınamadığında (örn. "TCMB", "XML bozuk").</summary>
    public KurBulunamadiException(string kaynak, string neden, Exception? icHata = null)
        : base($"{kaynak} kurları alınamadı: {neden}", icHata)
    {
        Neden = neden;
    }
}
