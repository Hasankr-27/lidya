using PortfolioSim.Business.Kur;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Fiyat;

/// <summary>
/// Döviz çiftlerinin (USDTRY, EURTRY, GBPTRY, CHFTRY, JPYTRY) fiyatını verir.
///
/// Nasıl çalışır:
/// 1. Günlük referans kur alınır (varsayılan TcmbKurServisi; FrankfurterKurServisi de takılabilir). Kur servisi önbellek tutar.
/// 2. Bu kur, simüle piyasada o sembolün BAŞLANGIÇ fiyatı yapılır (yeni bir gün kuru gelince tekrar).
/// 3. Gün içi hareket, mevcut simülasyonun rastgele yürüyüşüyle (SimuleFiyatSaglayici.AdimIlerle)
///    bu gerçek kurun etrafında üretilir.
/// Yani gördüğünüz fiyat "gerçek günlük kur + simüle gün içi dalgalanma"dır; anlık piyasa fiyatı DEĞİLDİR.
///
/// Kur alınamazsa KurBulunamadiException fırlar; BilesikFiyatSaglayici bunu yakalayıp tamamen simüle fiyata düşer.
/// </summary>
public class DovizFiyatSaglayici : IFiyatSaglayici
{
    private readonly GunlukKurServisiTemel _kurServisi;
    private readonly SimuleFiyatSaglayici _piyasa;

    // Her sembolün hangi günün kuruna sabitlendiği; yeni gün kuru gelince tekrar sabitlenir.
    private readonly Dictionary<string, DateOnly> _sabitlenenGun = new();

    public string KaynakAdi => $"{_kurServisi.KaynakAdi} + simüle gün içi hareket";

    public DovizFiyatSaglayici(GunlukKurServisiTemel kurServisi, SimuleFiyatSaglayici piyasa)
    {
        _kurServisi = kurServisi;
        _piyasa = piyasa;
    }

    public async Task<decimal> GuncelFiyatAlAsync(Varlik varlik)
    {
        if (varlik.Piyasa != Piyasa.Doviz || !DovizCiftiCoz(varlik.Sembol, out var birim))
            throw new FiyatAlinamadiException(varlik.Sembol, "TL karşısında bir döviz çifti değil (örn. USDTRY)");

        var kurlar = await _kurServisi.KurlariGetirAsync();   // günde bir ağ isteği, sonrası önbellek
        if (!kurlar.TlKarsiliklari.TryGetValue(birim, out var gunlukKur))
            throw new KurBulunamadiException(birim, $"{_kurServisi.KaynakAdi} bu para birimini sağlamıyor");

        // Yeni bir günün kuru geldiyse simülasyonu o kurdan yeniden başlat.
        if (!_sabitlenenGun.TryGetValue(varlik.Sembol, out var gun) || gun != kurlar.KurTarihi)
        {
            _piyasa.FiyatSabitle(varlik.Sembol, gunlukKur);
            _sabitlenenGun[varlik.Sembol] = kurlar.KurTarihi;
        }

        // Simüle piyasa AdimIlerle ile ilerledikçe fiyat günlük kurun etrafında dalgalanır.
        return _piyasa.MevcutFiyat(varlik.Sembol);
    }

    /// <summary>"USDTRY" → USD. Son üç harf TRY olmalı, ilk üç harf desteklenen bir para birimi olmalı.</summary>
    private static bool DovizCiftiCoz(string sembol, out ParaBirimi birim)
    {
        birim = default;
        return sembol.Length == 6
            && sembol.EndsWith("TRY", StringComparison.OrdinalIgnoreCase)
            && Enum.TryParse(sembol[..3], ignoreCase: true, out birim)
            && birim != ParaBirimi.TRY;
    }
}
