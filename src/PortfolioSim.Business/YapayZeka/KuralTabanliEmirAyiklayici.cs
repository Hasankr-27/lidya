using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Gemini'ye ulaşılamadığında (çevrimdışı yedek) emir cümlesini yapay zeka olmadan, düzenli ifadelerle ayıklar ve
/// modelle AYNI şemada JSON üretir. Böylece doğrulama ve onay akışı iki durumda da aynıdır.
///
/// Kurallar (EmirAyiklama.txt'deki model talimatıyla aynı):
///   - Fiyat yoksa Piyasa.
///   - "340 dolardan al" gibi belirli fiyattan işlem, "düşerse al", "çıkarsa sat" → Limit.
///   - "düşerse sat", "çıkarsa al" (koruma) → Stop.
///   - "limit/stop/piyasa emri" açıkça yazılmışsa o kullanılır.
/// Emin olunamayan alan null bırakılır; neyin eksik olduğunu doğrulayıcı kullanıcıya sorar.
/// </summary>
public static partial class KuralTabanliEmirAyiklayici
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static string JsonUret(string mesaj)
    {
        string kucuk = (mesaj ?? "").ToLower(Tr);

        // Fiyat ifadesi ("340 dolardan", "300 TL'den", "$340") ayrıca bulunur ve sembol aranırken metinden çıkarılır;
        // yoksa "dolardan" kelimesi USDTRY sanılırdı.
        var fiyatEslesme = FiyatIfadesi().Match(kucuk);
        decimal? fiyat = fiyatEslesme.Success ? SayiOku(fiyatEslesme.Groups["sayi"].Value) : null;
        string fiyatsiz = fiyatEslesme.Success ? kucuk.Remove(fiyatEslesme.Index, fiyatEslesme.Length) : kucuk;

        var semboller = NiyetSiniflandirici.SembolleriBul(fiyatsiz);
        if (semboller.Count == 0)
            semboller = NiyetSiniflandirici.SembolleriBul(kucuk);
        string? sembol = semboller.Count == 1 ? semboller[0] : null;   // birden fazla varlık geçiyorsa belirsiz

        bool al = AlIfadesi().IsMatch(kucuk);
        bool sat = SatIfadesi().IsMatch(kucuk);
        string? yon = al == sat ? null : al ? "Al" : "Sat";   // ikisi birden ya da hiçbiri: belirsiz

        decimal? adet = NiyetSiniflandirici.AdetBul(kucuk);

        string? tur = TurBul(kucuk, yon, fiyat);
        if (tur == "Piyasa")
            fiyat = null;

        return JsonSerializer.Serialize(new { sembol, yon, emirTuru = tur, adet, fiyat });
    }

    private static string? TurBul(string kucuk, string? yon, decimal? fiyat)
    {
        if (AcikTur().Match(kucuk) is { Success: true } acik)
            return acik.Groups[1].Value switch { "limit" => "Limit", "stop" => "Stop", _ => "Piyasa" };
        if (fiyat is null)
            return "Piyasa";

        bool dususte = DususIfadesi().IsMatch(kucuk);
        bool yukseliste = YukselisIfadesi().IsMatch(kucuk);
        if (!dususte && !yukseliste)
            return "Limit";   // "340 dolardan al": belirli fiyattan
        if (yon is null || dususte == yukseliste)
            return null;      // yön yoksa ya da iki koşul birden geçiyorsa belirsiz

        // Daha iyi fiyat beklemek → Limit; zararı sınırlamak / yükselişi kaçırmamak → Stop.
        return (dususte && yon == "Al") || (yukseliste && yon == "Sat") ? "Limit" : "Stop";
    }

    /// <summary>"1.250,50" (Türkçe), "1250.5" ve "340" biçimlerini okur.</summary>
    private static decimal? SayiOku(string metin)
    {
        string s = metin.Trim().TrimEnd('.', ',');
        if (s.Contains(','))
            s = s.Replace(".", "").Replace(',', '.');
        else if (BinlikNokta().IsMatch(s))
            s = s.Replace(".", "");
        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    /// <summary>
    /// Para birimi ya da ayrılma eki olan sayı: "340 dolardan", "340$", "300 tl'den", "300 liradan", "1.250,50'den",
    /// "$340". Adet ifadesi ("5 adet") burada yakalanmaz.
    /// </summary>
    [GeneratedRegex(
        @"\$\s*(?<sayi>\d[\d.,]*)" +
        @"|(?<sayi>\d[\d.,]*)\s*(?:\$|usd\b|dolar\w*|tl\b|tl['’]\w*|lira\w*|₺|euro\w*|eur\b)" +
        @"|(?<sayi>\d[\d.,]*)\s*['’]?\s*(?:den|dan|ten|tan)(?!\w)" +
        @"|(?<sayi>\d[\d.,]*)\s*seviye\w*" +
        // "280'in altına düşerse", "300'e çıkarsa", "250 olursa": sayıdan sonra kısa bir ek ve koşul kelimesi
        @"|(?<sayi>\d[\d.,]*)\s*['’]?\s*\w{0,4}\s+(?:alt\w*|[üu]st\w*|d[üu][şs]\w*|in(?:erse|ince)|[çc][ıi]k\w*|y[üu]ksel\w*|olursa|olunca)",
        RegexOptions.CultureInvariant)]
    private static partial Regex FiyatIfadesi();

    /// <summary>Alış: "al", "alın", "alış", "almak istiyorum", "satın al". (Soru biçimleri niyet aşamasında elenir.)</summary>
    [GeneratedRegex(@"(?<!\w)(al|al[ıi]n|al[ıi][şs]|al[ıi]m|almak|alal[ıi]m)(?!\w)", RegexOptions.CultureInvariant)]
    private static partial Regex AlIfadesi();

    /// <summary>Satış: "sat", "satış", "satmak". "satın al" alıştır, burada sayılmaz.</summary>
    [GeneratedRegex(@"(?<!\w)(sat|sat[ıi][şs]|sat[ıi]m|satmak|satal[ıi]m)(?!\w)", RegexOptions.CultureInvariant)]
    private static partial Regex SatIfadesi();

    [GeneratedRegex(@"(?<!\w)(limit|stop|piyasa)\s*(emri|emir|ile|fiyat)", RegexOptions.CultureInvariant)]
    private static partial Regex AcikTur();

    [GeneratedRegex(@"d[üu][şs](erse|ünce|unce|tüğünde|tugunde|er\s+de)|in(erse|ince)|gerilerse", RegexOptions.CultureInvariant)]
    private static partial Regex DususIfadesi();

    [GeneratedRegex(@"[çc][ıi]k(arsa|ınca|inca|tığında)|y[üu]ksel(irse|ince)|a[şs]arsa|ge[çc]erse", RegexOptions.CultureInvariant)]
    private static partial Regex YukselisIfadesi();

    [GeneratedRegex(@"^\d{1,3}(\.\d{3})+$", RegexOptions.CultureInvariant)]
    private static partial Regex BinlikNokta();
}
