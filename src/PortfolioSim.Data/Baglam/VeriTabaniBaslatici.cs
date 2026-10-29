using Microsoft.EntityFrameworkCore;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Data.Baglam;

/// <summary>Uygulama açılışında veritabanını hazırlar. Kaç kez çalıştırılırsa çalıştırılsın sonuç aynıdır.</summary>
public static class VeriTabaniBaslatici
{
    public static void Hazirla(PortfolioSimContext baglam)
    {
        // Bekleyen migration'ları uygular; veritabanı yoksa oluşturur.
        baglam.Database.Migrate();

        // Katalogdaki varlıklardan veritabanında OLMAYANLARI ekle; var olanlara dokunma (tekrar çalışınca çoğalmaz).
        var kayitliSemboller = baglam.Varliklar.Select(v => v.Sembol).ToHashSet();
        var eksikler = VarlikKatalogu.Olustur().Where(v => !kayitliSemboller.Contains(v.Sembol)).ToList();

        if (eksikler.Count > 0)
        {
            baglam.Varliklar.AddRange(eksikler);
            baglam.SaveChanges();
        }
    }
}
