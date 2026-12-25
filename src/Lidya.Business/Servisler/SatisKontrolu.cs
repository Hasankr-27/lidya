using Lidya.Domain.Emirler;
using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;

namespace Lidya.Business.Servisler;

/// <summary>Bir varlıkta satılabilecek adet ve nereden geldiği.</summary>
/// <param name="PozisyonAdedi">Hesaptaki pozisyon (yoksa 0).</param>
/// <param name="BekleyenSatisAdedi">Aynı varlıkta bekleyen satış emirlerinin (piyasa, limit, stop) toplam adedi.</param>
public sealed record SatilabilirAdet(string Sembol, decimal PozisyonAdedi, decimal BekleyenSatisAdedi)
{
    /// <summary>Pozisyon − bekleyen satışlar; eksiye düşmez.</summary>
    public decimal Adet => Math.Max(0, PozisyonAdedi - BekleyenSatisAdedi);

    /// <summary>İstenen adet satılabilir mi?</summary>
    public bool Yeterli(decimal istenen) => istenen <= Adet;
}

/// <summary>Kurala uymayan bekleyen satış emri ve o andaki durum.</summary>
/// <param name="OncekiBekleyenSatis">Bu emirden önce verilmiş, aynı varlıktaki bekleyen satışların toplamı.</param>
/// <param name="Satilabilir">Bu emir verilirken satılabilecek en fazla adet.</param>
public sealed record UymayanSatisEmri(Emir Emir, decimal PozisyonAdedi, decimal OncekiBekleyenSatis, decimal Satilabilir);

/// <summary>
/// Satış emri kuralı: bir satış emri, satılabilir adetten fazlası için verilemez.
///   satılabilir adet = pozisyon adedi − aynı varlıktaki bekleyen satış emirlerinin toplamı
///
/// Kontrol emir KAYDEDİLMEDEN önce EmirServisi.EmirVer içinde yapılır; arayüzden, asistanın taslağından ya da
/// başka bir yerden gelen her emir aynı yoldan geçer. Böylece "pozisyonu olmayan varlıkta bekleyen stop satış"
/// gibi hiç gerçekleşemeyecek emirler veritabanına girmez. Saf hesap: veritabanına ve ağa dokunmaz.
/// </summary>
public static class SatisKontrolu
{
    /// <param name="emirler">Hesabın emirleri (durumu ne olursa olsun); yalnızca bekleyen satışlar sayılır.</param>
    /// <param name="haric">Sayılmayacak emir (kontrol edilen emrin kendisi, kayıtlıysa).</param>
    public static SatilabilirAdet Hesapla(Hesap hesap, Varlik varlik, IEnumerable<Emir> emirler, Emir? haric = null)
    {
        decimal pozisyon = hesap.PozisyonBul(varlik)?.Adet ?? 0m;
        decimal bekleyen = emirler
            .Where(e => !ReferenceEquals(e, haric) && !(haric is { Id: > 0 } && e.Id == haric.Id))
            .Where(e => AyniHesap(hesap, e)
                        && e.Durum == EmirDurumu.Bekliyor
                        && e.Yon == EmirYonu.Sat
                        && e.Varlik.Sembol == varlik.Sembol)
            .Sum(e => e.Adet);
        return new SatilabilirAdet(varlik.Sembol, pozisyon, bekleyen);
    }

    /// <summary>Emir formunun önizlemesi için: hesaptaki her varlığın (pozisyon ya da bekleyen satış varsa) satılabilir adedi.</summary>
    public static IReadOnlyDictionary<string, SatilabilirAdet> HepsiniHesapla(Hesap hesap, IEnumerable<Emir> emirler)
    {
        var liste = emirler.ToList();
        return hesap.Pozisyonlar.Select(p => p.Varlik)
            .Concat(liste.Where(e => e.Durum == EmirDurumu.Bekliyor && e.Yon == EmirYonu.Sat).Select(e => e.Varlik))
            .DistinctBy(v => v.Sembol)
            .ToDictionary(v => v.Sembol, v => Hesapla(hesap, v, liste), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Satış emrinde istenen adet satılabilir adetten fazlaysa SatilabilirAdetAsildiException fırlatır. Alış emrine
    /// dokunmaz (alışta nakit kontrolü emir gerçekleşirken yapılır).
    /// </summary>
    public static void Dogrula(Emir emir, IEnumerable<Emir> hesabinEmirleri)
    {
        if (emir.Yon != EmirYonu.Sat)
            return;

        var s = Hesapla(emir.Hesap, emir.Varlik, hesabinEmirleri, haric: emir);
        if (!s.Yeterli(emir.Adet))
            throw new SatilabilirAdetAsildiException(s.Sembol, s.PozisyonAdedi, s.BekleyenSatisAdedi, s.Adet, emir.Adet);
    }

    /// <summary>
    /// Kurala UYMAYAN bekleyen satış emirleri (kural gelmeden önce kaydedilmiş olanlar). Emirler veriliş sırasıyla
    /// değerlendirilir: her emir, kendinden önce verilmiş bekleyen satışlar düşüldükten sonra kalan adede sığıyor mu?
    /// Yalnızca listeler; hiçbir emri iptal etmez.
    /// </summary>
    public static IReadOnlyList<UymayanSatisEmri> UymayanBekleyenSatislar(Hesap hesap, IEnumerable<Emir> emirler)
    {
        var sonuc = new List<UymayanSatisEmri>();
        var satislar = emirler
            .Where(e => AyniHesap(hesap, e) && e.Durum == EmirDurumu.Bekliyor && e.Yon == EmirYonu.Sat)
            .OrderBy(e => e.OlusturmaZamani).ThenBy(e => e.Id)
            .GroupBy(e => e.Varlik.Sembol);
        foreach (var grup in satislar)
        {
            decimal pozisyon = hesap.PozisyonBul(grup.First().Varlik)?.Adet ?? 0m;
            decimal onceki = 0m;
            foreach (var emir in grup)
            {
                decimal kalan = Math.Max(0, pozisyon - onceki);
                if (emir.Adet > kalan)
                    sonuc.Add(new UymayanSatisEmri(emir, pozisyon, onceki, kalan));
                onceki += emir.Adet;
            }
        }
        return sonuc;
    }

    /// <summary>Kayıtlı emirde Id karşılaştırılır; henüz kaydedilmemiş (Id = 0) nesnelerde aynı Hesap nesnesi mi diye bakılır.</summary>
    private static bool AyniHesap(Hesap hesap, Emir e) =>
        hesap.Id != 0 ? e.HesapId == hesap.Id : ReferenceEquals(e.Hesap, hesap);
}
