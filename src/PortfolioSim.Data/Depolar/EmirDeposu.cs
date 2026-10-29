using Microsoft.EntityFrameworkCore;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Data.Depolar;

/// <summary>Emirlere özel sorgular.</summary>
public class EmirDeposu : VeriDeposu<Emir>
{
    public EmirDeposu(PortfolioSimContext baglam) : base(baglam)
    {
    }

    /// <summary>Durumu "Bekliyor" olan emirleri; EmirMotoru'nun ihtiyaç duyduğu hesap ve varlıkla birlikte getirir.</summary>
    public IReadOnlyList<Emir> BekleyenleriGetir() =>
        Baglam.Emirler
            .Include(e => e.Varlik)
            .Include(e => e.Hesap)
            .ThenInclude(h => h.Pozisyonlar)
            .ThenInclude(p => p.Varlik)
            .Where(e => e.Durum == EmirDurumu.Bekliyor)
            .OrderBy(e => e.Id)
            .ToList();

    /// <summary>Bir hesabın tüm emirleri, en yenisi önce.</summary>
    public IReadOnlyList<Emir> HesabinEmirleri(int hesapId) =>
        Baglam.Emirler
            .Include(e => e.Varlik)
            .Where(e => e.HesapId == hesapId)
            .OrderByDescending(e => e.Id)
            .ToList();

    public bool HesabinEmriVarMi(int hesapId) => Baglam.Emirler.Any(e => e.HesapId == hesapId);
}
