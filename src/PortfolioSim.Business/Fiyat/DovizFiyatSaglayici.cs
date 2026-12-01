using PortfolioSim.Business.Kur;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Fiyat;

/// <summary>
/// Döviz çiftlerinin (USDTRY, EURTRY, GBPTRY, CHFTRY, JPYTRY) fiyatını verir.
///
/// Referans: günlük resmi kur (varsayılan TcmbKurServisi; FrankfurterKurServisi de takılabilir, ikisi de
/// GunlukKurServisiTemel). Kur servisi önbellek tutar, her fiyat isteğinde ağa çıkmaz.
/// Gün içi hareket ReferansliFiyatSaglayiciTemel'deki gibi simülasyonla bu kurun etrafında üretilir;
/// yeni günün kuru gelince (kur tarihi değişince) simülasyon yeniden o kura sabitlenir.
/// Yani gördüğünüz fiyat "gerçek günlük kur + simüle gün içi dalgalanma"dır; anlık piyasa fiyatı DEĞİLDİR.
///
/// Kur alınamazsa KurBulunamadiException fırlar; BilesikFiyatSaglayici bunu yakalayıp tamamen simüle fiyata düşer.
/// </summary>
public class DovizFiyatSaglayici : ReferansliFiyatSaglayiciTemel
{
    private readonly GunlukKurServisiTemel _kurServisi;

    public override string KaynakAdi => $"{_kurServisi.KaynakAdi} + simüle gün içi hareket";

    public DovizFiyatSaglayici(GunlukKurServisiTemel kurServisi, SimuleFiyatSaglayici piyasa) : base(piyasa)
    {
        _kurServisi = kurServisi;
    }

    protected override async Task<ReferansFiyat> ReferansFiyatAlAsync(Varlik varlik)
    {
        if (varlik.Piyasa != Piyasa.Doviz || !DovizCiftiCoz(varlik.Sembol, out var birim))
            throw new FiyatAlinamadiException(varlik.Sembol, "TL karşısında bir döviz çifti değil (örn. USDTRY)");

        var kurlar = await _kurServisi.KurlariGetirAsync();   // önbellekli; her çağrıda ağa çıkmaz
        if (!kurlar.TlKarsiliklari.TryGetValue(birim, out var gunlukKur))
            throw new KurBulunamadiException(birim, $"{_kurServisi.KaynakAdi} bu para birimini sağlamıyor");

        // Damga = kur tarihi: aynı günün kuru saatte bir tekrar çekilse de simülasyon sıfırlanmaz.
        return new ReferansFiyat(gunlukKur, kurlar.KurTarihi.ToString("yyyy-MM-dd"));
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
