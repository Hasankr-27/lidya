using Microsoft.Data.Sqlite;

namespace PortfolioSim.Business.Servisler;

/// <summary>
/// Veritabanı dosyası açılamadığında kullanıcıya anlaşılır Türkçe mesaj üretir ve istenirse bozuk dosyayı
/// yedek adıyla kenara alır; uygulama yeni, boş bir veritabanıyla açılabilir. Eski dosya SİLİNMEZ.
/// </summary>
public static class VeritabaniKurtarici
{
    // SQLite hata kodları: 11 = SQLITE_CORRUPT (dosya bozuk), 26 = SQLITE_NOTADB (dosya bir veritabanı değil).
    private const int SqliteBozuk = 11;
    private const int SqliteVeritabaniDegil = 26;
    private const int SqliteKilitli = 5;

    /// <summary>Hata, dosyanın bozuk ya da SQLite veritabanı olmamasından mı kaynaklanıyor? (iç hatalara da bakar)</summary>
    public static bool BozukMu(Exception ex) =>
        SqliteHatasi(ex) is { SqliteErrorCode: SqliteBozuk or SqliteVeritabaniDegil };

    /// <summary>Hata bir veritabanı (SQLite) hatası mı? Değilse çağıran kendi genel mesajını gösterir.</summary>
    public static bool VeritabaniHatasiMi(Exception ex) => SqliteHatasi(ex) is not null;

    /// <summary>
    /// Kullanıcıya gösterilecek açıklama: ne oldu, dosya nerede, ne yapılabilir. Ham İngilizce SQLite mesajı
    /// yalnızca en sonda "teknik ayrıntı" olarak yer alır.
    /// </summary>
    public static string KullaniciMesaji(Exception ex, string dosyaYolu)
    {
        var sqlite = SqliteHatasi(ex);
        string ne = sqlite?.SqliteErrorCode switch
        {
            SqliteBozuk or SqliteVeritabaniDegil => "Veritabanı dosyası bozuk ya da bir PortfolioSim veritabanı değil.",
            SqliteKilitli => "Veritabanı dosyası başka bir program tarafından kullanılıyor (kilitli).",
            _ => "Veritabanı dosyası açılamadı.",
        };
        // Satırlar kısa tutulur: mesaj kutusu uzun satırı kaydırmadan kesebiliyor.
        string neYapilir = BozukMu(ex)
            ? "Dosyayı yeniden adlandırıp (örn. portfoysim.eski.db) uygulamayı yeniden\n" +
              "başlatırsanız temiz bir veritabanıyla devam edilir; eski dosya silinmez."
            : "Uygulamanın başka bir kopyası açıksa kapatıp yeniden deneyin.\n" +
              "Sorun sürerse dosyayı yeniden adlandırıp uygulamayı yeniden başlatın.";

        return $"{ne}\n\nDosya: {dosyaYolu}\n\n{neYapilir}\n\nTeknik ayrıntı: {(sqlite ?? ex).Message}";
    }

    /// <summary>
    /// Bozuk dosyayı (ve varsa -wal / -shm eklerini) aynı klasörde "portfoysim.bozuk-YYYYMMDD-HHMMSS.db" adıyla
    /// kenara alır. Böylece aynı yolda yeni, boş bir veritabanı oluşturulabilir. Yedeğin tam yolunu döner.
    /// Taşınamazsa (izin, dosya kilitli) IOException / UnauthorizedAccessException iletilir.
    /// </summary>
    public static string KenaraAl(string dosyaYolu, DateTime? zaman = null)
    {
        // Havuzdaki açık bağlantılar dosyayı tutar; Windows'ta taşımadan önce bırakılmalı.
        SqliteConnection.ClearAllPools();

        string klasor = Path.GetDirectoryName(Path.GetFullPath(dosyaYolu))!;
        string ad = Path.GetFileNameWithoutExtension(dosyaYolu);
        string uzanti = Path.GetExtension(dosyaYolu);
        string damga = (zaman ?? DateTime.Now).ToString("yyyyMMdd-HHmmss");
        string yedek = Path.Combine(klasor, $"{ad}.bozuk-{damga}{uzanti}");

        File.Move(dosyaYolu, yedek);
        foreach (var ek in new[] { "-wal", "-shm" })
        {
            if (File.Exists(dosyaYolu + ek))
                File.Move(dosyaYolu + ek, yedek + ek);
        }
        return yedek;
    }

    private static SqliteException? SqliteHatasi(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
        {
            if (ex is SqliteException s)
                return s;
        }
        return null;
    }
}
