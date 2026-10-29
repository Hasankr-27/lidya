using PortfolioSim.Business.Fiyat;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Motor;

/// <summary>
/// Bekleyen emirleri güncel fiyatla kontrol eder; koşulu sağlayanı gerçekleştirir,
/// hesap bakiyesini ve pozisyonu günceller, Islem kaydı üretir.
/// </summary>
public class EmirMotoru
{
    private readonly List<Emir> _bekleyenEmirler = new();
    private readonly List<Islem> _islemler = new();
    private readonly List<string> _uyarilar = new();

    public IReadOnlyList<Emir> BekleyenEmirler => _bekleyenEmirler;
    public IReadOnlyList<Islem> Islemler => _islemler;

    /// <summary>Gerçekleştirilemeyip iptal edilen emirlerin nedenleri (örn. yetersiz bakiye).</summary>
    public IReadOnlyList<string> Uyarilar => _uyarilar;

    /// <summary>Emri bekleyenler listesine ekler. Zaten sonuçlanmış emir eklenemez.</summary>
    public void EmirEkle(Emir emir)
    {
        if (emir.Durum != EmirDurumu.Bekliyor)
            throw new GecersizEmirException("Sadece bekleyen emirler motora eklenebilir.");
        _bekleyenEmirler.Add(emir);
    }

    /// <summary>
    /// Sağlayıcıdan her varlık için bir adım yeni fiyat alır ve o fiyatla emirleri işler.
    /// Gerçekleşen işlemleri döndürür.
    /// </summary>
    public IReadOnlyList<Islem> Isle(IFiyatSaglayici fiyatSaglayici)
    {
        var yeniIslemler = new List<Islem>();

        // Aynı varlık için birden fazla emir olsa da fiyat adımı tek sefer ilerlesin diye sembollere göre grupluyoruz.
        var varliklar = _bekleyenEmirler
            .GroupBy(e => e.Varlik.Sembol)
            .Select(g => g.First().Varlik)
            .ToList();

        foreach (var varlik in varliklar)
        {
            decimal fiyat = fiyatSaglayici.SonrakiFiyat(varlik.Sembol);
            yeniIslemler.AddRange(FiyatIleIsle(varlik, fiyat));
        }

        return yeniIslemler;
    }

    /// <summary>Verilen güncel fiyatla, o varlığa ait bekleyen emirleri kontrol edip koşulu sağlayanları gerçekleştirir.</summary>
    public IReadOnlyList<Islem> FiyatIleIsle(Varlik varlik, decimal guncelFiyat)
    {
        varlik.FiyatGuncelle(guncelFiyat);
        var yeniIslemler = new List<Islem>();

        // ToList(): döngü sırasında asıl listeden emir sildiğimiz için kopya üzerinde dönüyoruz.
        var adaylar = _bekleyenEmirler
            .Where(e => e.Varlik.Sembol == varlik.Sembol)
            .ToList();

        foreach (var emir in adaylar)
        {
            if (!emir.KosulSaglandiMi(guncelFiyat))
                continue;

            try
            {
                var islem = EmriGerceklestir(emir, guncelFiyat);
                yeniIslemler.Add(islem);
                _islemler.Add(islem);
            }
            catch (Exception ex) when (ex is YetersizBakiyeException or GecersizEmirException)
            {
                // Bakiye veya adet yetmiyorsa emir iptal edilir; diğer emirlerin işlenmesi durmaz.
                emir.IptalEt();
                _uyarilar.Add($"{emir.Varlik.Sembol} {emir.Yon} emri iptal edildi: {ex.Message}");
            }

            _bekleyenEmirler.Remove(emir);
        }

        return yeniIslemler;
    }

    /// <summary>Emri güncel fiyattan uygular: önce hesap güncellenir, hata yoksa emir gerçekleşti işaretlenir.</summary>
    private static Islem EmriGerceklestir(Emir emir, decimal fiyat)
    {
        if (emir.Yon == EmirYonu.Alis)
            emir.Hesap.AlisUygula(emir.Varlik, emir.Adet, fiyat);
        else
            emir.Hesap.SatisUygula(emir.Varlik, emir.Adet, fiyat);

        emir.Gerceklestir();
        return new Islem(emir.Hesap, emir.Varlik, emir.Yon, emir.Adet, fiyat);
    }
}
