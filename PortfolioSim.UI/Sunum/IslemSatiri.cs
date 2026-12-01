using PortfolioSim.Domain.Enums;

namespace PortfolioSim.UI.Sunum;

/// <summary>
/// "Yatırımlarım" grid'inin bir satırı: gerçekleşmiş tek bir alış veya satış işlemi.
/// Metin alanları gösterime hazır; "...Sayi" / "Zaman" alanları sıralama ve özet şeridi için.
/// </summary>
public class IslemSatiri : IRozetliSatir
{
    public string Tarih { get; set; } = string.Empty;
    public string Sembol { get; set; } = string.Empty;

    /// <summary>Sembol rozetinin rengi için (ABD mavi, BIST yeşil, Döviz turuncu).</summary>
    public Piyasa PiyasaDeger { get; set; }

    /// <summary>"Alış" veya "Satış" (filtre satırında bu metinle süzülür).</summary>
    public string Yon { get; set; } = string.Empty;
    public string Adet { get; set; } = string.Empty;

    /// <summary>İşlem fiyatı, varlığın kendi para biriminde (örn. AAPL için USD).</summary>
    public string Fiyat { get; set; } = string.Empty;

    /// <summary>Brüt tutar (adet × fiyat), hesap para biriminde; komisyon ayrı kolonda.</summary>
    public string Tutar { get; set; } = string.Empty;

    /// <summary>Ödenen komisyon, hesap para biriminde.</summary>
    public string Komisyon { get; set; } = string.Empty;

    // Ham değerler (sıralama, renk ve özet şeridi için)
    public DateTime Zaman { get; set; }
    public EmirYonu YonDeger { get; set; }
    public decimal AdetSayi { get; set; }
    public decimal FiyatSayi { get; set; }
    public decimal TutarSayi { get; set; }
    public decimal KomisyonSayi { get; set; }
}
