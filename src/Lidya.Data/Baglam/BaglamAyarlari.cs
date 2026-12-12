using Microsoft.EntityFrameworkCore;

namespace Lidya.Data.Baglam;

/// <summary>SQLite bağlantı ayarlarını tek yerden üretir. Bağlantı yerel bir dosyadır, gizli bilgi içermez.</summary>
public static class BaglamAyarlari
{
    public const string VarsayilanDosya = "portfoysim.db";

    public static DbContextOptions<LidyaContext> SqliteDosyasi(string dosyaYolu = VarsayilanDosya) =>
        new DbContextOptionsBuilder<LidyaContext>()
            .UseSqlite($"Data Source={dosyaYolu}")
            .Options;
}
