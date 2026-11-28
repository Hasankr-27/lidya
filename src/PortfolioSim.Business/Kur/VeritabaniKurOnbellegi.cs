using Microsoft.EntityFrameworkCore;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Kur;

/// <summary>
/// Günlük kurları veritabanındaki "Kurlar" tablosunda saklar; uygulama gün içinde kapatılıp açılsa da
/// API'ye tekrar gidilmez. Her işlem için kısa ömürlü kendi bağlamını açar, böylece uygulamanın
/// ana oturumundan bağımsız çalışır.
/// </summary>
public class VeritabaniKurOnbellegi : IKurOnbellegi
{
    private readonly DbContextOptions<PortfolioSimContext> _ayarlar;

    public VeritabaniKurOnbellegi(DbContextOptions<PortfolioSimContext> ayarlar)
    {
        _ayarlar = ayarlar;
    }

    public IReadOnlyList<KurKaydi> KurlariGetir()
    {
        using var baglam = new PortfolioSimContext(_ayarlar);
        return new KurDeposu(baglam).Listele();
    }

    public void Kaydet(IReadOnlyList<KurKaydi> kurlar)
    {
        using var baglam = new PortfolioSimContext(_ayarlar);
        new KurDeposu(baglam).EkleVeyaGuncelle(kurlar);
    }
}
