using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PortfolioSim.Data.Baglam;

/// <summary>
/// Sadece "dotnet ef migrations ..." komutları için: araç bağlamı nasıl oluşturacağını buradan öğrenir.
/// Çalışma zamanında kullanılmaz. Bağlantı yerel bir SQLite dosyasıdır, gizli bilgi içermez.
/// </summary>
public class PortfolioSimContextFabrikasi : IDesignTimeDbContextFactory<PortfolioSimContext>
{
    public PortfolioSimContext CreateDbContext(string[] args)
    {
        var ayarlar = new DbContextOptionsBuilder<PortfolioSimContext>()
            .UseSqlite("Data Source=portfoysim.db")
            .Options;
        return new PortfolioSimContext(ayarlar);
    }
}
