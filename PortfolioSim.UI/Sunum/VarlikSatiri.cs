using PortfolioSim.Domain.Enums;

namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Varlıklar grid'inin bir satırı; emir formundaki varlık seçim listesi (LookUpEdit) de bunu kullanır.
/// </summary>
public class VarlikSatiri : IRozetliSatir
{
    public string Sembol { get; set; } = string.Empty;
    public string Ad { get; set; } = string.Empty;
    public string Piyasa { get; set; } = string.Empty;
    public string Tur { get; set; } = string.Empty;
    public string ParaBirimi { get; set; } = string.Empty;
    public string GuncelFiyat { get; set; } = string.Empty;

    /// <summary>Bir önceki fiyat güncellemesine göre değişim yüzdesi (yön oku ile, örn. "▲ %+0,36").</summary>
    public string Degisim { get; set; } = string.Empty;

    /// <summary>Fiyatın geldiği kaynak (örn. "Simülasyon", "TCMB + simüle gün içi hareket").</summary>
    public string Kaynak { get; set; } = string.Empty;

    // Sıralama, renklendirme ve emir önizlemesi için ham değerler
    public decimal GuncelFiyatSayi { get; set; }
    public decimal DegisimSayi { get; set; }
    public Piyasa PiyasaDeger { get; set; }
    public VarlikTuru TurDeger { get; set; }
    public ParaBirimi ParaBirimiDeger { get; set; }

    /// <summary>LookUpEdit'te görünen metin: "AAPL — Apple".</summary>
    public string Gorunen => $"{Sembol} — {Ad}";
}
