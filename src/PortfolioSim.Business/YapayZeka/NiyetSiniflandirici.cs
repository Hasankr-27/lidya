using System.Globalization;
using System.Text.RegularExpressions;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>Kullanıcı mesajının amacı.</summary>
public enum SoruNiyeti
{
    /// <summary>Genel bilgi (ör. "Limit emri nedir?"): portföy verisi gönderilmez.</summary>
    GenelBilgi,

    /// <summary>Kullanıcının kendi portföyü (ör. "Nakit oranım ne?"): portföy özeti sistem bağlamına eklenir.</summary>
    Portfoy,
}

/// <summary>
/// Basit, anahtar kelimeye dayalı niyet ayrımı. Amaç gereksiz veri göndermemek (token tasarrufu, gizlilik):
/// portföy özeti yalnızca soru portföyle ilgiliyse modele gider.
///
/// "emir" kelimesi tek başına yetmez: "Limit emri nedir?" genel bir sorudur. Emirde yalnızca "emirlerim",
/// "emrim", "bekleyen emir" gibi kullanıcının KENDİ emirlerini anlatan biçimler sayılır.
/// "kâr" için kelime başı aranır; "karşı", "karar" yanlışlıkla yakalanmaz.
/// </summary>
public static partial class NiyetSiniflandirici
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static SoruNiyeti Siniflandir(string? mesaj)
    {
        if (string.IsNullOrWhiteSpace(mesaj))
            return SoruNiyeti.GenelBilgi;
        return PortfoyIfadesi().IsMatch(mesaj.ToLower(Tr)) ? SoruNiyeti.Portfoy : SoruNiyeti.GenelBilgi;
    }

    public static bool PortfoyleIlgiliMi(string? mesaj) => Siniflandir(mesaj) == SoruNiyeti.Portfoy;

    [GeneratedRegex(
        @"portf[öo]y|pozisyon|bakiye|nakit|zarar|\bk[âa]r(\b|d[ae]|[ıi]m|[ıi]n)|\brisk|a[ğg][ıi]rl[ıi]k|da[ğg][ıi]l[ıi]m|yo[ğg]unla[şs]" +
        @"|ne kadar|ka[çc] (adet|tane|lot)|emirlerim|emrim|emirim|bekleyen emir|hesab[ıi]m|simülasyonum|elimde|sahip oldu[ğg]um" +
        @"|ald[ıi][ğg][ıi]m|satt[ıi][ğg][ıi]m|i[şs]lemlerim|maliyetim|getirim",
        RegexOptions.CultureInvariant)]
    private static partial Regex PortfoyIfadesi();
}
