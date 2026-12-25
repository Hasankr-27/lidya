using Lidya.Business.Fiyat;
using Lidya.Domain.Enums;
using Lidya.Domain.Modeller;
using static Lidya.Business.YapayZeka.OzetBicimi;

namespace Lidya.Business.Portfoy;

/// <summary>
/// "Portföyümde risk nerede yoğunlaşıyor?" sorusunun SAYI cevabı. Grafik kartı da, Gemini'ye giden metin de,
/// çevrimdışı özet de bu tek nesneden okunur; bu yüzden ekrandaki ve metindeki rakamlar birebir aynıdır.
///
/// Bütün yüzdeler toplam portföy değerine (nakit DAHİL) göredir ve 1 basamağa yuvarlanır (PORTFÖY ÖZETİ ile aynı kural).
/// Tutarlar hesap para birimindedir.
/// </summary>
/// <param name="Pozisyonlar">Pozisyon ağırlıkları, değere göre büyükten küçüğe.</param>
/// <param name="ParaBirimleri">
/// Para birimine göre dağılım, büyükten küçüğe (nakit hesabın para biriminde sayılır). TRY ve USD hep vardır.
/// </param>
/// <param name="EnBuyukPozisyon">En büyük pozisyon; pozisyon yoksa null.</param>
public sealed record RiskDagilimi(
    ParaBirimi HesapParaBirimi,
    decimal ToplamDeger,
    decimal Nakit,
    decimal NakitAgirligi,
    IReadOnlyList<PozisyonAgirligi> Pozisyonlar,
    IReadOnlyList<ParaBirimiPayi> ParaBirimleri,
    PozisyonAgirligi? EnBuyukPozisyon,
    DateTime HesaplanmaZamani)
{
    /// <summary>Grafikte ve metinde nakit diliminin adı.</summary>
    public const string NakitAdi = "Nakit";

    /// <summary>Nakit oranının ekranda/metinde yazılışı ("%40,0").</summary>
    public string NakitAgirligiMetni => YuzdeMetni(NakitAgirligi);
}

/// <param name="Piyasa">Grafikte dilimin rengi için (ABD mavi, BIST yeşil, Döviz sarı tonları).</param>
/// <param name="ParaBirimi">
/// Pozisyonun taşıdığı para birimi riski (para birimi dağılımında bu sayılır). Hisselerde fiyatın para birimi
/// (AAPL → USD, THYAO → TRY); döviz çiftinde çiftin İLK para birimi (EURTRY → EUR), çünkü elde tutulan o paradır.
/// </param>
/// <param name="GuncelDeger">Hesap para biriminde.</param>
/// <param name="Agirlik">Toplam portföy değerindeki payı (%).</param>
public sealed record PozisyonAgirligi(string Sembol, Piyasa Piyasa, ParaBirimi ParaBirimi, decimal GuncelDeger, decimal Agirlik)
{
    /// <summary>"%23,4": grafik etiketi ve metin aynı biçimi kullanır.</summary>
    public string AgirlikMetni => YuzdeMetni(Agirlik);
}

/// <param name="Deger">Bu para birimindeki pozisyonların değeri + (hesap para birimiyse) nakit; hesap para biriminde.</param>
/// <param name="Agirlik">Toplam portföy değerindeki payı (%).</param>
public sealed record ParaBirimiPayi(ParaBirimi ParaBirimi, decimal Deger, decimal Agirlik)
{
    public string AgirlikMetni => YuzdeMetni(Agirlik);
}

/// <summary>
/// PortfoyHesaplayici'nin ürettiği özetten risk dağılımını hesaplar. Saf hesap: ağ ve veritabanı yok,
/// aynı özet her zaman aynı sonucu verir (test edilebilir).
/// </summary>
public static class RiskDagilimiHesaplayici
{
    /// <summary>Para birimi grafiğinde, pozisyon olmasa da her zaman gösterilen birimler.</summary>
    public static readonly ParaBirimi[] HepGosterilenler = [ParaBirimi.TRY, ParaBirimi.USD];

    private static readonly Dictionary<string, Piyasa> Piyasalar =
        VarlikKatalogu.Olustur().ToDictionary(v => v.Sembol, v => v.Piyasa, StringComparer.OrdinalIgnoreCase);

    public static RiskDagilimi Hesapla(PortfoyOzeti ozet, DateTime? simdi = null)
    {
        decimal toplam = ozet.ToplamDeger;

        // Ağırlık = pozisyonun güncel değeri / toplam değer (nakit dahil). PortfoyOzetiUreticisi ile aynı formül.
        var pozisyonlar = ozet.Pozisyonlar
            .Select(p => new PozisyonAgirligi(p.Sembol, Piyasalar.GetValueOrDefault(p.Sembol),
                RiskParaBirimi(p.Sembol, p.FiyatParaBirimi), p.GuncelDeger, Yuzde(p.GuncelDeger, toplam)))
            .OrderByDescending(p => p.GuncelDeger)
            .ToList();

        // Para birimi payı: o birimdeki pozisyonların değeri, hesap para birimine nakit de eklenir.
        // Yüzde, yuvarlanmış ağırlıkların toplamından değil tutardan hesaplanır (yuvarlama hatası birikmez).
        // Sıra: değeri büyükten küçüğe; eşitse enum sırası (TRY, USD, EUR, ...).
        var birimler = HepGosterilenler
            .Concat(pozisyonlar.Select(p => p.ParaBirimi))
            .Append(ozet.ParaBirimi)
            .Distinct()
            .Select(birim =>
            {
                decimal deger = pozisyonlar.Where(p => p.ParaBirimi == birim).Sum(p => p.GuncelDeger)
                                + (birim == ozet.ParaBirimi ? ozet.Nakit : 0);
                return new ParaBirimiPayi(birim, deger, Yuzde(deger, toplam));
            })
            .OrderByDescending(b => b.Deger)
            .ThenBy(b => b.ParaBirimi)
            .ToList();

        return new RiskDagilimi(ozet.ParaBirimi, toplam, ozet.Nakit, Yuzde(ozet.Nakit, toplam), pozisyonlar, birimler,
            pozisyonlar.FirstOrDefault(), simdi ?? DateTime.Now);
    }

    /// <summary>
    /// Pozisyonun hangi para biriminin riskini taşıdığı. EURTRY TL ile fiyatlanır ama elde tutulan Euro'dur:
    /// Euro değer kaybederse pozisyon da kaybeder. Bu yüzden döviz çiftinde ilk para birimi esas alınır;
    /// hisselerde (ABD → USD, BIST → TRY) fiyatın para birimi.
    /// </summary>
    public static ParaBirimi RiskParaBirimi(string sembol, ParaBirimi fiyatParaBirimi) =>
        Piyasalar.GetValueOrDefault(sembol) == Piyasa.Doviz && DovizFiyatSaglayici.DovizCiftiCoz(sembol, out var birim)
            ? birim
            : fiyatParaBirimi;
}
