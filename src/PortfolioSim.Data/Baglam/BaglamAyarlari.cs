using Microsoft.EntityFrameworkCore;

namespace PortfolioSim.Data.Baglam;

/// <summary>SQLite bağlantı ayarlarını tek yerden üretir. Bağlantı yerel bir dosyadır, gizli bilgi içermez.</summary>
public static class BaglamAyarlari
{
    public const string VarsayilanDosya = "portfoysim.db";

    public static DbContextOptions<PortfolioSimContext> SqliteDosyasi(string dosyaYolu = VarsayilanDosya) =>
        new DbContextOptionsBuilder<PortfolioSimContext>()
            .UseSqlite($"Data Source={dosyaYolu}")
            .Options;
}
