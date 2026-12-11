using PortfolioSim.Domain.Enums;

namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Emirler grid'inin bir satırı. Metin alanları gösterime hazır; "...Sayi" / "Zaman" alanları sıralama için.
/// </summary>
public class EmirSatiri : IRozetliSatir
{
    public int No { get; set; }
    public string Tarih { get; set; } = string.Empty;
    public string Sembol { get; set; } = string.Empty;

    /// <summary>Sembol rozetinin rengi için (ABD mavi, BIST yeşil, Döviz turuncu).</summary>
    public Piyasa PiyasaDeger { get; set; }
    public string Yon { get; set; } = string.Empty;
    public string Tur { get; set; } = string.Empty;
    public string Adet { get; set; } = string.Empty;

    /// <summary>Limit veya stop fiyatı; piyasa emrinde "—".</summary>
    public string EmirFiyati { get; set; } = string.Empty;

    public string Durum { get; set; } = string.Empty;

    /// <summary>Emir gerçekleştiyse işlem fiyatı (varlığın para biriminde), yoksa boş.</summary>
    public string GerceklesenFiyat { get; set; } = string.Empty;

    /// <summary>Emir gerçekleştiyse hesaba etkisi (hesap para biriminde, komisyon dahil), yoksa boş.</summary>
    public string NetTutar { get; set; } = string.Empty;

    /// <summary>Emir iptal edildiyse nedeni (örn. "Yetersiz bakiye", "Kullanıcı iptal etti"); yoksa boş.</summary>
    public string Aciklama { get; set; } = string.Empty;

    /// <summary>Yalnızca "Bekliyor" durumundaki emir iptal edilebilir (sağ tık menüsü buna bakar).</summary>
    public bool BekliyorMu { get; set; }

    // Sıralama için ham değerler
    public DateTime Zaman { get; set; }
    public decimal AdetSayi { get; set; }
    public decimal EmirFiyatiSayi { get; set; }
    public decimal GerceklesenFiyatSayi { get; set; }
    public decimal NetTutarSayi { get; set; }
}
