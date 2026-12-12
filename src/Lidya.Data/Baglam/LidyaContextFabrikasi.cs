using Microsoft.EntityFrameworkCore.Design;

namespace Lidya.Data.Baglam;

/// <summary>
/// Sadece "dotnet ef migrations ..." komutları için: araç bağlamı nasıl oluşturacağını buradan öğrenir.
/// Çalışma zamanında kullanılmaz.
/// </summary>
public class LidyaContextFabrikasi : IDesignTimeDbContextFactory<LidyaContext>
{
    public LidyaContext CreateDbContext(string[] args) => new(BaglamAyarlari.SqliteDosyasi());
}
