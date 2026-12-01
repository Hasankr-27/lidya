namespace PortfolioSim.UI.Sunum;

/// <summary>Fiyat grafiğinde yatay çizgiyle gösterilen seviyenin türü.</summary>
public enum SeviyeTuru
{
    /// <summary>Açık pozisyonun ortalama maliyeti (kesikli çizgi).</summary>
    Maliyet,

    /// <summary>Bekleyen limit veya stop emrinin fiyatı.</summary>
    BekleyenEmir,
}

/// <summary>
/// Fiyat grafiğinde çizilecek yatay seviye: hangi varlık, ne tür, hangi fiyat (VARLIĞIN para biriminde,
/// grafik de o birimde) ve çizginin etiketi ("Ort. maliyet: 61,47 TRY", "Limit alış 48,50").
/// Her ekran tazelemesinde yeniden üretilir; emir gerçekleşince/iptal olunca listeden düşer, çizgi de kalkar.
/// </summary>
public sealed record GrafikSeviyesi(string Sembol, SeviyeTuru Tur, decimal Fiyat, string Etiket);
