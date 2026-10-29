using Microsoft.EntityFrameworkCore;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Data.Depolar;

/// <summary>Hesaba özel sorgular; genel CRUD'u VeriDeposu'ndan miras alır.</summary>
public class HesapDeposu : VeriDeposu<Hesap>
{
    public HesapDeposu(PortfolioSimContext baglam) : base(baglam)
    {
    }

    /// <summary>Hesabı pozisyonları ve pozisyonların varlıklarıyla birlikte getirir.</summary>
    public Hesap? PozisyonlarlaGetir(int hesapId) =>
        Baglam.Hesaplar
            .Include(h => h.Pozisyonlar)
            .ThenInclude(p => p.Varlik)
            .FirstOrDefault(h => h.Id == hesapId);
}
