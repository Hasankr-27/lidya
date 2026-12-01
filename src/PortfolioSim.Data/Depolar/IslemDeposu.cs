using Microsoft.EntityFrameworkCore;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Data.Depolar;

/// <summary>İşlem geçmişine özel sorgular.</summary>
public class IslemDeposu : VeriDeposu<Islem>
{
    public IslemDeposu(PortfolioSimContext baglam) : base(baglam)
    {
    }

    /// <summary>Bir hesabın işlem geçmişi, en yenisi önce.</summary>
    public IReadOnlyList<Islem> HesabinIslemleri(int hesapId) =>
        Baglam.Islemler
            .Include(i => i.Varlik)
            .Where(i => i.HesapId == hesapId)
            .OrderByDescending(i => i.Id)
            .ToList();

    /// <summary>Her hesabın işlem sayısı (hesap Id → sayı); tek sorguyla, kayıtları belleğe çekmeden.</summary>
    public Dictionary<int, int> HesapBasinaIslemSayilari() =>
        Baglam.Islemler
            .GroupBy(i => i.HesapId)
            .Select(g => new { HesapId = g.Key, Sayi = g.Count() })
            .ToDictionary(x => x.HesapId, x => x.Sayi);
}
