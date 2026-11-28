using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Business.Kur;

/// <summary>
/// Önce asıl kur servisini (örn. Frankfurter) dener; kur bulunamazsa yedeğe (örn. SimuleKurServisi) düşer.
/// Hangi kaynağın kullanıldığı değiştiğinde günlüğe yazar.
/// </summary>
public class YedekliKurServisi : IKurServisi
{
    private readonly IKurServisi _asil;
    private readonly IKurServisi _yedek;
    private readonly List<string> _gunluk = new();
    private bool? _sonKullanilanAsilMiydi;

    public IReadOnlyList<string> Gunluk => _gunluk;

    public YedekliKurServisi(IKurServisi asil, IKurServisi yedek)
    {
        _asil = asil;
        _yedek = yedek;
    }

    public decimal Cevir(decimal tutar, ParaBirimi kaynak, ParaBirimi hedef)
    {
        try
        {
            decimal sonuc = _asil.Cevir(tutar, kaynak, hedef);
            KaynakDegistiyseYaz(asilMi: true, $"Kur kaynağı: {_asil.GetType().Name}");
            return sonuc;
        }
        catch (KurBulunamadiException ex)
        {
            KaynakDegistiyseYaz(asilMi: false, $"Asıl kur kaynağı kullanılamadı ({ex.Message}); {_yedek.GetType().Name} kullanılıyor");
            return _yedek.Cevir(tutar, kaynak, hedef);
        }
    }

    // Her çeviride değil, sadece kaynak değiştiğinde yaz (günlük şişmesin).
    private void KaynakDegistiyseYaz(bool asilMi, string mesaj)
    {
        if (_sonKullanilanAsilMiydi == asilMi)
            return;
        _sonKullanilanAsilMiydi = asilMi;
        _gunluk.Add($"{DateTime.Now:HH:mm:ss} {mesaj}");
    }
}
