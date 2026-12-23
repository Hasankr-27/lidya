using System.Globalization;
using Lidya.Business.Portfoy;
using Lidya.Domain.Enums;
using Lidya.Domain.Modeller;

namespace Lidya.Business.Rapor;

/// <summary>
/// Portföy raporunun verisini hazırlar: değerleri PortfoyHesaplayici'dan alır, Türkçe biçimde metne çevirir.
/// PDF'e çizim arayüzün işidir (DevExpress XtraPrinting); burada çizim yoktur, bu yüzden test edilebilir.
/// </summary>
public class PortfoyRaporuHazirlayici
{
    public const string RaporBasligi = "Lidya — Portföy Raporu";
    public const string UyariMetni = "Eğitim amaçlı simülasyondur, yatırım tavsiyesi değildir.";

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private readonly PortfoyHesaplayici _hesaplayici;
    private readonly TimeProvider _zaman;

    /// <param name="zaman">Oluşturulma zamanı için saat; testlerde sabit bir saat verilir. Verilmezse sistem saati.</param>
    public PortfoyRaporuHazirlayici(PortfoyHesaplayici hesaplayici, TimeProvider? zaman = null)
    {
        _hesaplayici = hesaplayici;
        _zaman = zaman ?? TimeProvider.System;
    }

    /// <param name="hesap">Raporu alınacak simülasyon (hesap).</param>
    /// <param name="veriKaynagi">Fiyatların hangi kaynaktan geldiği (ör. "ABD: Finnhub | BIST: Simülasyon | Döviz: TCMB").</param>
    public async Task<PortfoyRaporu> HazirlaAsync(Hesap hesap, string veriKaynagi)
    {
        ArgumentNullException.ThrowIfNull(hesap);

        PortfoyOzeti ozet = await _hesaplayici.HesaplaAsync(hesap);
        ParaBirimi birim = ozet.ParaBirimi;
        var varliklar = hesap.Pozisyonlar.ToDictionary(p => p.Varlik.Sembol, p => p.Varlik, StringComparer.OrdinalIgnoreCase);

        var satirlar = ozet.Pozisyonlar
            .OrderBy(p => p.Sembol, StringComparer.Ordinal)
            .Select(p => SatiraCevir(p, varliklar[p.Sembol]))
            .ToList();

        string[] kolonlar =
        [
            "Sembol", "Adet", $"Ort. maliyet ({birim})", "Güncel fiyat",
            $"Güncel değer ({birim})", $"Kâr/zarar ({birim})", "K/Z %",
        ];

        DateTime yerel = _zaman.GetLocalNow().DateTime;
        string kaynak = string.IsNullOrWhiteSpace(veriKaynagi) ? "—" : veriKaynagi.Trim();

        return new PortfoyRaporu(
            RaporBasligi,
            hesap.Ad,
            yerel.ToString("dd.MM.yyyy HH:mm", Tr),
            Para(ozet.Nakit, birim),
            kolonlar,
            satirlar,
            Para(ozet.ToplamDeger, birim),
            IsaretliPara(ozet.ToplamKarZarar, birim),
            ozet.ToplamKarZarar,
            "Veri kaynağı: " + kaynak,
            UyariMetni);
    }

    /// <summary>Tek pozisyonu tablo satırına çevirir. Güncel fiyat varlığın kendi para biriminde, diğerleri hesap biriminde.</summary>
    private static RaporSatiri SatiraCevir(PozisyonDegeri d, Varlik varlik) => new(
        d.Sembol,
        d.Adet.ToString(varlik.Tur == VarlikTuru.Hisse ? "N0" : "N2", Tr),
        d.OrtalamaMaliyet.ToString("N2", Tr),
        $"{d.GuncelFiyat.ToString(varlik.Tur == VarlikTuru.Doviz ? "N4" : "N2", Tr)} {d.FiyatParaBirimi}",
        d.GuncelDeger.ToString("N2", Tr),
        Isaret(d.KarZarar) + d.KarZarar.ToString("N2", Tr),
        "%" + Isaret(d.KarZararYuzdesi) + d.KarZararYuzdesi.ToString("N2", Tr),
        d.KarZarar);

    private static string Isaret(decimal deger) => deger > 0 ? "+" : "";

    private static string Para(decimal tutar, ParaBirimi birim) => $"{tutar.ToString("N2", Tr)} {birim}";

    private static string IsaretliPara(decimal tutar, ParaBirimi birim) => Isaret(tutar) + Para(tutar, birim);
}
