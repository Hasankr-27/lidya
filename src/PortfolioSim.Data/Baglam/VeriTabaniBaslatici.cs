using Microsoft.EntityFrameworkCore;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Data.Baglam;

/// <summary>Uygulama açılışında veritabanını hazırlar ve boşsa örnek veri koyar.</summary>
public static class VeriTabaniBaslatici
{
    public static void Hazirla(PortfolioSimContext baglam)
    {
        baglam.Database.Migrate();   // bekleyen migration varsa uygular, yoksa veritabanını oluşturur

        if (!baglam.Varliklar.Any())
        {
            baglam.Varliklar.AddRange(
                new Varlik("THYAO", "Türk Hava Yolları", VarlikTuru.Hisse, 200m),
                new Varlik("GARAN", "Garanti BBVA", VarlikTuru.Hisse, 120m),
                new Varlik("ASELS", "Aselsan", VarlikTuru.Hisse, 90m),
                new Varlik("BTC", "Bitcoin", VarlikTuru.Kripto, 2_000_000m));
        }

        if (!baglam.Hesaplar.Any())
            baglam.Hesaplar.Add(new Hesap("Demo Kullanıcı", 100_000m));

        baglam.SaveChanges();
    }
}
