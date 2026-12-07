using System.Globalization;
using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Asistana giden özet metinlerinin (portföy ve varlık özeti) ortak sayı/tarih biçimi.
/// Hepsi Türkçe kültürle yazılır: 1.234,56 TRY, %+2,5, 02.12.2026.
/// </summary>
internal static class OzetBicimi
{
    public static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static string PiyasaAdi(Piyasa p) => p switch
    {
        Piyasa.ABD => "ABD",
        Piyasa.BIST => "BIST",
        Piyasa.Doviz => "Döviz",
        _ => p.ToString(),
    };

    public static string YonAdi(EmirYonu y) => y == EmirYonu.Al ? "Alış" : "Satış";

    public static string Sayi(decimal d) => d.ToString("#,0.####", Tr);

    public static string Tutar(decimal d, string birim) => $"{d.ToString("N2", Tr)} {birim}";

    public static string Tutar(decimal d, ParaBirimi birim) => Tutar(d, birim.ToString());

    /// <summary>Birim fiyat: küçük fiyatlarda (ör. JPYTRY 0,3180) dört basamağa kadar gösterir.</summary>
    public static string BirimFiyat(decimal d, ParaBirimi birim) => $"{d.ToString(Math.Abs(d) < 10 ? "#,0.00##" : "N2", Tr)} {birim}";

    public static string Isaretli(decimal d, string birim) => (d > 0 ? "+" : "") + Tutar(d, birim);

    public static string YuzdeMetni(decimal d, bool isaretli = false) => "%" + (isaretli && d > 0 ? "+" : "") + d.ToString("0.0", Tr);

    public static string Tarih(DateTime d) => d.ToString("dd.MM.yyyy", Tr);

    public static string TarihSaat(DateTime d) => d.ToString("dd.MM.yyyy HH:mm", Tr);

    /// <summary>Pay / payda yüzdesi, 1 basamak; payda sıfırsa 0.</summary>
    public static decimal Yuzde(decimal pay, decimal payda) => payda == 0 ? 0 : Math.Round(pay / payda * 100m, 1);

    public static decimal Para(decimal tutar) => Math.Round(tutar, 2, MidpointRounding.AwayFromZero);
}
