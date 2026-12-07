namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Uygulamanın yazı kademeleri tek yerde. Her kontrol kendi yazısını burada tanımlı kademeden alır;
/// böylece aynı görevdeki metinler (ör. tüm küçük etiketler) her ekranda aynı boyutta ve ağırlıkta olur.
/// </summary>
public static class Yazilar
{
    private const string Aile = "Segoe UI";
    private const string YariKalin = "Segoe UI Semibold";

    /// <summary>Bölüm başlığı: sağ paneldeki "Emir ver", "Simülasyon".</summary>
    public static readonly Font BolumBasligi = new(YariKalin, 12f);

    /// <summary>Özet kartındaki büyük rakam (portföy değeri, nakit...).</summary>
    public static readonly Font KartDegeri = new(YariKalin, 16f);

    /// <summary>Küçük, soluk etiket: kart başlıkları, form alan adları.</summary>
    public static readonly Font Etiket = new(Aile, 9f);
}
