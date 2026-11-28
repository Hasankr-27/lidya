using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Kur;

/// <summary>Günlük kurların saklandığı yer. Bellek (test) veya veritabanı olabilir.</summary>
public interface IKurOnbellegi
{
    /// <summary>En son kaydedilen kurlar (her para birimi için bir kayıt).</summary>
    IReadOnlyList<KurKaydi> KurlariGetir();

    /// <summary>Kurları kaydeder; aynı para biriminin eski kaydı güncellenir.</summary>
    void Kaydet(IReadOnlyList<KurKaydi> kurlar);
}

/// <summary>Sadece bellekte tutan önbellek; uygulama kapanınca kaybolur. Testlerde ve varsayılan olarak kullanılır.</summary>
public class BellekKurOnbellegi : IKurOnbellegi
{
    private readonly List<KurKaydi> _kurlar = new();

    public IReadOnlyList<KurKaydi> KurlariGetir() => _kurlar.ToList();

    public void Kaydet(IReadOnlyList<KurKaydi> kurlar)
    {
        _kurlar.RemoveAll(eski => kurlar.Any(yeni => yeni.ParaBirimi == eski.ParaBirimi));
        _kurlar.AddRange(kurlar);
    }
}
