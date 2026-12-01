using PortfolioSim.Domain.Enums;

namespace PortfolioSim.UI.Sunum;

/// <summary>
/// "Yatırımlarım" sekmesinin alt şeridi: ekrandaki (filtrelenmiş olabilir) işlemlerin toplamları.
/// Yeni bir hesap yapmaz; işlem kayıtlarındaki hazır tutarları toplar.
/// </summary>
public sealed record IslemOzeti(decimal ToplamAlis, decimal ToplamSatis, decimal ToplamKomisyon, int IslemSayisi)
{
    public static IslemOzeti Topla(IEnumerable<IslemSatiri> satirlar)
    {
        decimal alis = 0, satis = 0, komisyon = 0;
        int sayi = 0;
        foreach (var s in satirlar)
        {
            if (s.YonDeger == EmirYonu.Al)
                alis += s.TutarSayi;
            else
                satis += s.TutarSayi;
            komisyon += s.KomisyonSayi;
            sayi++;
        }
        return new IslemOzeti(alis, satis, komisyon, sayi);
    }
}
