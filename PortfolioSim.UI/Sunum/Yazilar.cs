namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Uygulamanın yazı kademeleri tek yerde. Her kontrol yazısını burada tanımlı kademeden alır;
/// böylece aynı görevdeki metinler (ör. tüm küçük etiketler) her ekranda aynı boyutta ve ağırlıkta olur.
///
/// Kademeler, büyükten küçüğe (her biri boyut veya ağırlıkla bir öncekinden ayrışır):
///   kart değeri 16 yarı kalın  →  bölüm başlığı 12 yarı kalın  →  sekme başlığı 11 (seçili sekme yarı kalın)
///   →  grid hücresi 10,5  →  kolon başlığı 10 yarı kalın  →  gövde 10  →  yardımcı/soluk metin 9.
/// Gövde yazısı DevExpress'in varsayılan yazısı yapılır (Tema.Uygula); ayrıca yazı verilmeyen her kontrol onu kullanır.
/// </summary>
public static class Yazilar
{
    private const string Aile = "Segoe UI";
    private const string YariKalin = "Segoe UI Semibold";

    /// <summary>Özet kartındaki büyük rakam (portföy değeri, nakit, seçili varlığın fiyatı).</summary>
    public static readonly Font KartDegeri = new(YariKalin, 16f);

    /// <summary>Bölüm başlığı: "Emir ver", "Simülasyon", "Finans asistanı", grafik başlıkları.</summary>
    public static readonly Font BolumBasligi = new(YariKalin, 12f);

    /// <summary>Sekme başlığı; seçili sekme yarı kalın.</summary>
    public static readonly Font Sekme = new(Aile, 11f);
    public static readonly Font SekmeSecili = new(YariKalin, 11f);

    /// <summary>Grid hücreleri: tablodaki sayılar okunaklı olsun diye gövdeden bir kademe büyük.</summary>
    public static readonly Font GridHucresi = new(Aile, 10.5f);

    /// <summary>Grid kolon başlıkları: hücreden küçük ama yarı kalın.</summary>
    public static readonly Font KolonBasligi = new(YariKalin, 10f);

    /// <summary>Gövde metni: giriş kutuları, düğmeler, seçim grupları (DevExpress varsayılan yazısı).</summary>
    public static readonly Font Govde = new(Aile, 10f);

    /// <summary>Birincil eylem düğmesi ("Emir ver", "Gönder").</summary>
    public static readonly Font BirincilDugme = new(YariKalin, 10.5f);

    /// <summary>Boş durum mesajı (grid'in ortasında).</summary>
    public static readonly Font BosDurum = new(Aile, 11f);

    /// <summary>Küçük, soluk yardımcı metin: kart ve alan etiketleri, kaynak, ipucu satırları.</summary>
    public static readonly Font Etiket = new(Aile, 9f);
}
