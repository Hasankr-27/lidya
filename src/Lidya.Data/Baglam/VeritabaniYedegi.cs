using System.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Lidya.Data.Baglam;

/// <summary>
/// Veritabanının o anki halini başka bir dosyaya kopyalar (SQLite'ın kendi yedekleme komutu). Dosyayı elle kopyalamaktan
/// farkı: bağlantı açıkken de tutarlı bir kopya alır. Veri silen bakım işlerinden önce çağrılır.
/// </summary>
public static class VeritabaniYedegi
{
    /// <summary>Bağlamın veritabanını <paramref name="hedefYol"/> dosyasına yedekler. Hedef varsa üzerine yazılır.</summary>
    public static void Al(LidyaContext baglam, string hedefYol)
    {
        var kaynak = (SqliteConnection)baglam.Database.GetDbConnection();
        bool kapaliydi = kaynak.State != ConnectionState.Open;
        if (kapaliydi)
            kaynak.Open();
        try
        {
            // Pooling kapalı: yedek dosyası bağlantı havuzunda açık kalıp kilitli durmasın.
            using var hedef = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = hedefYol, Pooling = false }.ToString());
            hedef.Open();
            kaynak.BackupDatabase(hedef);
        }
        finally
        {
            if (kapaliydi)
                kaynak.Close();
        }
    }
}
