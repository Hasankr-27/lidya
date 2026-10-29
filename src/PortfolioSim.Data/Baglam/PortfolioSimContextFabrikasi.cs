using Microsoft.EntityFrameworkCore.Design;

namespace PortfolioSim.Data.Baglam;

/// <summary>
/// Sadece "dotnet ef migrations ..." komutları için: araç bağlamı nasıl oluşturacağını buradan öğrenir.
/// Çalışma zamanında kullanılmaz.
/// </summary>
public class PortfolioSimContextFabrikasi : IDesignTimeDbContextFactory<PortfolioSimContext>
{
    public PortfolioSimContext CreateDbContext(string[] args) => new(BaglamAyarlari.SqliteDosyasi());
}
