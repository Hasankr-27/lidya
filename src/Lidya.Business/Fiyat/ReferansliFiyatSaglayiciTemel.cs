using Lidya.Domain.Modeller;

namespace Lidya.Business.Fiyat;

/// <summary>
/// "Gerçek referans fiyat + simüle gün içi hareket" kalıbının ortak atası (soyut, şablon metod).
/// DovizFiyatSaglayici (TCMB günlük kuru) ve FinnhubFiyatSaglayici (ABD hisse fiyatı) bundan türer.
///
/// Nasıl çalışır:
/// 1. Alt sınıf gerçek kaynaktan REFERANS fiyatı ve bir "damga" verir (kur tarihi, işlem zamanı gibi).
/// 2. Damga değiştiyse (yeni bir gerçek değer geldiyse) simüle piyasa o sembolde bu fiyata sabitlenir.
/// 3. Gün içi hareket, simülasyonun rastgele yürüyüşüyle (SimuleFiyatSaglayici.AdimIlerle) bu fiyatın etrafında üretilir:
///    sabitlenen fiyat REFERANS olur; simüle fiyat her turda ona doğru çekilir ve ±bant (döviz %2, hisse %5) dışına çıkamaz.
/// Gerçek kaynak sabit kalsa da (borsa kapalı, hafta sonu) fiyat ekranda canlı görünür; anlık piyasa fiyatı DEĞİLDİR.
/// </summary>
public abstract class ReferansliFiyatSaglayiciTemel : IFiyatSaglayici
{
    private readonly SimuleFiyatSaglayici _piyasa;

    // Her sembolün en son hangi damgaya sabitlendiği.
    private readonly Dictionary<string, string> _sabitlenenDamga = new(StringComparer.OrdinalIgnoreCase);

    protected ReferansliFiyatSaglayiciTemel(SimuleFiyatSaglayici piyasa)
    {
        _piyasa = piyasa;
    }

    public abstract string KaynakAdi { get; }

    /// <summary>Gerçek kaynaktan referans fiyat. Alınamazsa özel exception fırlatır (çağıran simülasyona düşer).</summary>
    protected abstract Task<ReferansFiyat> ReferansFiyatAlAsync(Varlik varlik);

    public async Task<decimal> GuncelFiyatAlAsync(Varlik varlik)
    {
        var referans = await ReferansFiyatAlAsync(varlik);

        // Yeni bir gerçek değer geldiyse simülasyonu o değerden yeniden başlat.
        if (!_sabitlenenDamga.TryGetValue(varlik.Sembol, out var damga) || damga != referans.Damga)
        {
            _piyasa.FiyatSabitle(varlik.Sembol, referans.Fiyat);
            _sabitlenenDamga[varlik.Sembol] = referans.Damga;
        }

        // Simüle piyasa AdimIlerle ile ilerledikçe fiyat referansın etrafında dalgalanır.
        return _piyasa.MevcutFiyat(varlik.Sembol);
    }
}

/// <summary>Gerçek kaynaktan gelen referans fiyat. Damga aynı kaldıkça simülasyon yeniden sabitlenmez.</summary>
public record ReferansFiyat(decimal Fiyat, string Damga);
