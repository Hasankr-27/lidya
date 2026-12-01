using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Fiyat;

/// <summary>
/// Varlığın piyasasına göre doğru sağlayıcıya yönlendirir. Varsayılan kurulum (bkz. VeriKaynaklari):
/// ABD → FinnhubFiyatSaglayici, Doviz → DovizFiyatSaglayici (TCMB), BIST → kayıtlı değil, simülasyondan gelir.
/// Kayıtlı sağlayıcı hata verirse yedek (simüle) sağlayıcıya düşer; uygulama çökmez.
/// Hangi sembol için hangi kaynağın kullanıldığı KullanilanKaynaklar'da durur; kaynak değiştiğinde Gunluk'e yazılır.
/// Kendisi de IFiyatSaglayici olduğu için kullanan taraf farkı görmez.
/// </summary>
public class BilesikFiyatSaglayici : IFiyatSaglayici
{
    private readonly Dictionary<Piyasa, IFiyatSaglayici> _saglayicilar = new();
    private readonly IFiyatSaglayici _yedekSaglayici;
    private readonly Dictionary<string, string> _kullanilanKaynaklar = new();
    private readonly List<string> _gunluk = new();
    private readonly List<string> _uyarilar = new();

    public string KaynakAdi => "Bileşik";

    /// <summary>Her sembolün en son hangi kaynaktan fiyatlandığı (arayüzde gösterilebilir).</summary>
    public IReadOnlyDictionary<string, string> KullanilanKaynaklar => _kullanilanKaynaklar;

    /// <summary>Kaynak seçimlerinin kaydı; her çağrıda değil, bir sembolün kaynağı değiştiğinde yazılır.</summary>
    public IReadOnlyList<string> Gunluk => _gunluk;

    /// <summary>Sadece gerçek kaynağın hata verip yedeğe düşüldüğü durumlar.</summary>
    public IReadOnlyList<string> Uyarilar => _uyarilar;

    public BilesikFiyatSaglayici(IFiyatSaglayici yedekSaglayici)
    {
        _yedekSaglayici = yedekSaglayici;
    }

    /// <summary>Bir piyasa için gerçek sağlayıcıyı kaydeder (örn. Piyasa.Doviz → DovizFiyatSaglayici).</summary>
    public void SaglayiciKaydet(Piyasa piyasa, IFiyatSaglayici saglayici)
    {
        _saglayicilar[piyasa] = saglayici;
    }

    public async Task<decimal> GuncelFiyatAlAsync(Varlik varlik)
    {
        if (!_saglayicilar.TryGetValue(varlik.Piyasa, out var saglayici))
        {
            decimal simule = await _yedekSaglayici.GuncelFiyatAlAsync(varlik);
            KaynakKaydet(varlik.Sembol, _yedekSaglayici.KaynakAdi, hata: null);
            return simule;
        }

        try
        {
            decimal fiyat = await saglayici.GuncelFiyatAlAsync(varlik);
            KaynakKaydet(varlik.Sembol, saglayici.KaynakAdi, hata: null);
            return fiyat;
        }
        catch (Exception ex)
        {
            // Gerçek kaynaklar ağ hatası, limit aşımı, bozuk yanıt gibi çok farklı hatalar verebilir;
            // hepsinde simülasyona düşüp nedenini kaydediyoruz.
            decimal yedekFiyat = await _yedekSaglayici.GuncelFiyatAlAsync(varlik);
            KaynakKaydet(varlik.Sembol, _yedekSaglayici.KaynakAdi, hata: $"{saglayici.KaynakAdi} hata verdi: {ex.Message}");
            return yedekFiyat;
        }
    }

    private void KaynakKaydet(string sembol, string kaynak, string? hata)
    {
        if (_kullanilanKaynaklar.TryGetValue(sembol, out var onceki) && onceki == kaynak)
            return;   // kaynak değişmedi, günlüğü şişirmeyelim

        _kullanilanKaynaklar[sembol] = kaynak;
        string zaman = DateTime.Now.ToString("HH:mm:ss");   // görüntüleme için yerel saat
        string mesaj = hata is null
            ? $"{zaman} {sembol}: kaynak {kaynak}"
            : $"{zaman} {sembol}: {hata}; {kaynak} kullanılıyor";
        _gunluk.Add(mesaj);
        if (hata is not null)
            _uyarilar.Add(mesaj);
    }
}
