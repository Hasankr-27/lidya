namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Varlıklar grid'inin bir satırı; emir formundaki varlık seçim listesi (LookUpEdit) de bunu kullanır.
/// </summary>
public class VarlikSatiri
{
    public string Sembol { get; set; } = string.Empty;
    public string Ad { get; set; } = string.Empty;
    public string Piyasa { get; set; } = string.Empty;
    public string Tur { get; set; } = string.Empty;
    public string ParaBirimi { get; set; } = string.Empty;
    public string GuncelFiyat { get; set; } = string.Empty;

    /// <summary>Bir önceki fiyat güncellemesine göre değişim yüzdesi.</summary>
    public string Degisim { get; set; } = string.Empty;

    /// <summary>Fiyatın geldiği kaynak (örn. "Simülasyon", "Frankfurter/TCMB + simüle gün içi hareket").</summary>
    public string Kaynak { get; set; } = string.Empty;

    // Sıralama ve renklendirme için ham sayılar
    public decimal GuncelFiyatSayi { get; set; }
    public decimal DegisimSayi { get; set; }

    /// <summary>LookUpEdit'te görünen metin: "AAPL — Apple".</summary>
    public string Gorunen => $"{Sembol} — {Ad}";
}
