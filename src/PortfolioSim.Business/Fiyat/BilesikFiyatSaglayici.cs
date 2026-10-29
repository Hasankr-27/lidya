using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Fiyat;

/// <summary>
/// Varlığın piyasasına göre doğru sağlayıcıya yönlendirir (örn. ABD → Finnhub, Doviz → Frankfurter).
/// Kayıtlı sağlayıcı yoksa veya hata verirse yedek (simüle) sağlayıcıya düşer; uygulama çökmez.
/// Kendisi de IFiyatSaglayici olduğu için kullanan taraf farkı görmez.
/// </summary>
public class BilesikFiyatSaglayici : IFiyatSaglayici
{
    private readonly Dictionary<Piyasa, IFiyatSaglayici> _saglayicilar = new();
    private readonly IFiyatSaglayici _yedekSaglayici;
    private readonly List<string> _uyarilar = new();

    /// <summary>Yedeğe düşülen durumların açıklaması (arayüzde gösterilebilir).</summary>
    public IReadOnlyList<string> Uyarilar => _uyarilar;

    public BilesikFiyatSaglayici(IFiyatSaglayici yedekSaglayici)
    {
        _yedekSaglayici = yedekSaglayici;
    }

    /// <summary>Bir piyasa için gerçek sağlayıcıyı kaydeder. Bugün hiçbiri kayıtlı değil; API'ler gelince buradan bağlanacak.</summary>
    public void SaglayiciKaydet(Piyasa piyasa, IFiyatSaglayici saglayici)
    {
        _saglayicilar[piyasa] = saglayici;
    }

    public async Task<decimal> GuncelFiyatAlAsync(Varlik varlik)
    {
        if (!_saglayicilar.TryGetValue(varlik.Piyasa, out var saglayici))
            return await _yedekSaglayici.GuncelFiyatAlAsync(varlik);

        try
        {
            return await saglayici.GuncelFiyatAlAsync(varlik);
        }
        catch (Exception ex)
        {
            // Gerçek kaynaklar ağ hatası, limit aşımı, bozuk yanıt gibi çok farklı hatalar verebilir;
            // hepsinde simülasyona düşüp nedenini kaydediyoruz.
            _uyarilar.Add($"{varlik.Sembol} fiyatı alınamadı, simüle fiyat kullanıldı: {ex.Message}");
            return await _yedekSaglayici.GuncelFiyatAlAsync(varlik);
        }
    }
}
