namespace PortfolioSim.Domain.Enums;

/// <summary>
/// Yapay zeka servisinden neden cevap alınamadığı (asistan bu durumda çevrimdışı yedeğe düşer).
/// Arayüz bu türe göre göstergenin yanına kısa bir sebep yazar.
/// </summary>
public enum YapayZekaHataTuru
{
    /// <summary>GEMINI_API_KEY ortam değişkeni tanımlı değil.</summary>
    AnahtarYok,

    /// <summary>yapayzeka.json okunamadı ya da model/uç nokta eksik.</summary>
    AyarHatasi,

    /// <summary>Sunucu anahtarı reddetti (HTTP 401/403 ya da 400 API_KEY_INVALID).</summary>
    GecersizAnahtar,

    /// <summary>Kota aşıldı (HTTP 429).</summary>
    Kota,

    /// <summary>Sunucu belirlenen sürede cevap vermedi.</summary>
    ZamanAsimi,

    /// <summary>Bağlantı kurulamadı (internet yok, DNS, proxy...).</summary>
    AgHatasi,

    /// <summary>Sunucu başka bir HTTP hatası döndürdü (500, 503...).</summary>
    SunucuHatasi,

    /// <summary>Yanıt geldi ama içinden metin çıkmadı (bozuk JSON, güvenlik filtresi).</summary>
    BozukYanit,
}
