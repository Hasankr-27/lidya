using PortfolioSim.Business.Gunluk;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Fiyat;

/// <summary>
/// Varlığın piyasasına göre doğru sağlayıcıya yönlendirir. Varsayılan kurulum (bkz. VeriKaynaklari):
/// ABD → FinnhubFiyatSaglayici, Doviz → DovizFiyatSaglayici (TCMB), BIST → kayıtlı değil, simülasyondan gelir.
/// Kayıtlı sağlayıcı hata verirse yedek (simüle) sağlayıcıya düşer; uygulama çökmez.
/// Hangi sembol için hangi kaynağın kullanıldığı KullanilanKaynaklar'da durur; kaynak değiştiğinde Gunluk'e yazılır.
///
/// Aykırı fiyat koruması (filtre verildiyse): gelen fiyat son geçerli fiyattan eşikten fazla saparsa kullanılmaz,
/// son geçerli fiyat döndürülür ve olay günlüğe yazılır. Örnek: Finnhub bir an hata verip yedeğe düşüldüğünde
/// simülasyon henüz gerçek fiyata sabitlenmemişse örnek başlangıç fiyatını (AAPL 230 USD) verir; bu fiyat
/// emir motoruna ve grafiğe ulaşmaz.
/// Kendisi de IFiyatSaglayici olduğu için kullanan taraf farkı görmez.
/// </summary>
public class BilesikFiyatSaglayici : IFiyatSaglayici
{
    private const string GunlukKaynagi = "Fiyat";

    private readonly Dictionary<Piyasa, IFiyatSaglayici> _saglayicilar = new();
    private readonly IFiyatSaglayici _yedekSaglayici;
    private readonly AykiriFiyatFiltresi? _filtre;
    private readonly IUygulamaGunlugu? _dosyaGunlugu;
    private readonly Dictionary<string, string> _kullanilanKaynaklar = new();
    private readonly List<string> _gunluk = new();
    private readonly List<string> _uyarilar = new();

    public string KaynakAdi => "Bileşik";

    /// <summary>Her sembolün en son hangi kaynaktan fiyatlandığı (arayüzde gösterilebilir).</summary>
    public IReadOnlyDictionary<string, string> KullanilanKaynaklar => _kullanilanKaynaklar;

    /// <summary>Kaynak seçimlerinin kaydı; her çağrıda değil, bir sembolün kaynağı değiştiğinde yazılır.</summary>
    public IReadOnlyList<string> Gunluk => _gunluk;

    /// <summary>Gerçek kaynağın hata verip yedeğe düşüldüğü ve aykırı fiyatın reddedildiği durumlar.</summary>
    public IReadOnlyList<string> Uyarilar => _uyarilar;

    /// <param name="yedekSaglayici">Kayıtsız piyasalar ve gerçek kaynak hataları için simülasyon.</param>
    /// <param name="aykiriFiltre">Verilirse aykırı fiyatlar ayıklanır (bkz. AykiriFiyatFiltresi).</param>
    /// <param name="gunluk">Verilirse yedeğe düşme ve aykırı fiyat olayları kalıcı günlüğe (portfoysim.log) de yazılır.</param>
    public BilesikFiyatSaglayici(IFiyatSaglayici yedekSaglayici, AykiriFiyatFiltresi? aykiriFiltre = null,
        IUygulamaGunlugu? gunluk = null)
    {
        _yedekSaglayici = yedekSaglayici;
        _filtre = aykiriFiltre;
        _dosyaGunlugu = gunluk;
    }

    /// <summary>Aykırı fiyat filtresi (yoksa null). Açılışta son kayıtlı fiyatlarla beslenebilir.</summary>
    public AykiriFiyatFiltresi? AykiriFiltre => _filtre;

    /// <summary>Bir piyasa için gerçek sağlayıcıyı kaydeder (örn. Piyasa.Doviz → DovizFiyatSaglayici).</summary>
    public void SaglayiciKaydet(Piyasa piyasa, IFiyatSaglayici saglayici)
    {
        _saglayicilar[piyasa] = saglayici;
    }

    public async Task<decimal> GuncelFiyatAlAsync(Varlik varlik) => Suz(varlik.Sembol, await HamFiyatAlAsync(varlik));

    private async Task<decimal> HamFiyatAlAsync(Varlik varlik)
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

    /// <summary>Filtre varsa fiyatı ondan geçirir; reddedilirse son geçerli fiyatı döndürür ve olayı günlüğe yazar.</summary>
    private decimal Suz(string sembol, decimal fiyat)
    {
        if (_filtre is null)
            return fiyat;
        var karar = _filtre.Degerlendir(sembol, fiyat);
        if (karar.Aciklama is not null)
            Uyar(karar.Aciklama);
        return karar.Fiyat;
    }

    private void KaynakKaydet(string sembol, string kaynak, string? hata)
    {
        if (_kullanilanKaynaklar.TryGetValue(sembol, out var onceki) && onceki == kaynak)
            return;   // kaynak değişmedi, günlüğü şişirmeyelim

        _kullanilanKaynaklar[sembol] = kaynak;
        if (hata is null)
            _gunluk.Add($"{DateTime.Now:HH:mm:ss} {sembol}: kaynak {kaynak}");   // görüntüleme için yerel saat
        else
            Uyar($"{sembol}: {hata}; {kaynak} kullanılıyor");
    }

    /// <summary>Uyarıyı ekrandaki günlüğe, uyarı listesine ve (varsa) kalıcı günlüğe yazar.</summary>
    private void Uyar(string mesaj)
    {
        string satir = $"{DateTime.Now:HH:mm:ss} {mesaj}";
        _gunluk.Add(satir);
        _uyarilar.Add(satir);
        _dosyaGunlugu?.Yaz(GunlukKaynagi, mesaj);
    }
}
