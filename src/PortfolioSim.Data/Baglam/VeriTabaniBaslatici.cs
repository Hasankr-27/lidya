using Microsoft.EntityFrameworkCore;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Data.Baglam;

/// <summary>Uygulama açılışında veritabanını hazırlar ve boşsa örnek veri koyar.</summary>
public static class VeriTabaniBaslatici
{
    public static void Hazirla(PortfolioSimContext baglam)
    {
        baglam.Database.Migrate();   // bekleyen migration'ları uygular

        if (!baglam.Varliklar.Any())
            baglam.Varliklar.AddRange(VarlikKatalogu.Olustur());

        if (!baglam.Hesaplar.Any())
        {
            var hesap = new Hesap("Demo Hesap");   // varsayılan para birimi TRY
            hesap.ParaYatir(100_000m);
            baglam.Hesaplar.Add(hesap);
        }

        baglam.SaveChanges();
    }
}
