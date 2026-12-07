using PortfolioSim.Domain.Enums;

namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Portföy grid'inin bir satırı. Sadece property'ler var, hiçbir hesap yapmaz.
/// Metin alanları ekranda gösterilmeye hazırdır (binlik ayraç, para birimi, yüzde işareti).
/// "...Sayi" ile biten alanlar ekranda görünmez; grid sıralamayı ve kâr/zarar rengini bunlara göre yapar.
/// </summary>
public class PozisyonSatiri : IRozetliSatir
{
    public string Sembol { get; set; } = string.Empty;

    /// <summary>Sembol rozetinin rengi için (ABD mavi, BIST yeşil, Döviz turuncu).</summary>
    public Piyasa PiyasaDeger { get; set; }

    /// <summary>Hesabın para birimi: maliyet, değer ve kâr/zarar bu birimdedir (hücrelerde yalnızca sayı yazar).</summary>
    public ParaBirimi HesapParaBirimi { get; set; }
    public string Adet { get; set; } = string.Empty;
    public string GuncelFiyat { get; set; } = string.Empty;
    public string OrtalamaMaliyet { get; set; } = string.Empty;
    public string Maliyet { get; set; } = string.Empty;
    public string GuncelDeger { get; set; } = string.Empty;
    public string KarZarar { get; set; } = string.Empty;
    public string KarZararYuzdesi { get; set; } = string.Empty;

    // Sıralama ve renklendirme için ham sayılar
    public decimal AdetSayi { get; set; }
    public decimal GuncelFiyatSayi { get; set; }
    public decimal OrtalamaMaliyetSayi { get; set; }
    public decimal MaliyetSayi { get; set; }
    public decimal GuncelDegerSayi { get; set; }
    public decimal KarZararSayi { get; set; }
    public decimal KarZararYuzdesiSayi { get; set; }
}
