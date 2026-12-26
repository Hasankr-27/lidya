using System.Globalization;
using System.Text.RegularExpressions;
using Lidya.Domain.Modeller;

namespace Lidya.Business.YapayZeka;

/// <summary>Kullanıcı mesajının amacı.</summary>
public enum SoruNiyeti
{
    /// <summary>Genel bilgi (ör. "Limit emri nedir?"): portföy verisi gönderilmez.</summary>
    GenelBilgi,

    /// <summary>Kullanıcının kendi portföyü (ör. "Nakit oranım ne?"): portföy özeti sistem bağlamına eklenir.</summary>
    Portfoy,

    /// <summary>
    /// Bir varlık için tavsiye/değerlendirme isteği (ör. "AAPL almamı önerir misin?"): o varlığın özeti
    /// (fiyat, dönem, pozisyon, alım etkisi, şirket verisi) sistem bağlamına eklenir.
    /// </summary>
    Varlik,

    /// <summary>
    /// Sembol belirtmeden tavsiye ya da piyasa hareketi sorusu (ör. "Ne alayım?", "Bir hisse önerir misin?",
    /// "Bugün öne çıkanlar"): tüm kataloğun piyasa görünümü (PiyasaGorunumuUreticisi) sistem bağlamına eklenir.
    /// </summary>
    Piyasa,

    /// <summary>
    /// Emir verme isteği (ör. "AAPL'yi 340 dolardan 5 adet al"): cümle modelden yapılandırılmış JSON'a çevrilir,
    /// C# ile doğrulanır ve kullanıcıya onaylatılacak bir emir taslağı olur. Emir ASLA otomatik kaydedilmez.
    /// </summary>
    Emir,

    /// <summary>
    /// Bekleyen emri iptal isteği (ör. "THYAO emrimi iptal et", "bekleyen emirlerimi iptal et"): asistan eşleşen
    /// bekleyen emirleri bir iptal kartında listeler (EmirIptalServisi). Emir ASLA asistan tarafından iptal edilmez;
    /// kullanıcı karttaki "İptal et" düğmesine basar.
    /// </summary>
    EmirIptali,
}

/// <summary>
/// Basit, anahtar kelimeye dayalı niyet ayrımı. Amaç gereksiz veri göndermemek (token tasarrufu, gizlilik):
/// portföy özeti yalnızca soru portföyle ilgiliyse, varlık özeti yalnızca bir varlık için tavsiye/değerlendirme
/// isteniyorsa modele gider.
///
/// "emir" kelimesi tek başına yetmez: "Limit emri nedir?" genel bir sorudur. Emirde yalnızca "emirlerim",
/// "emrim", "bekleyen emir" gibi kullanıcının KENDİ emirlerini anlatan biçimler sayılır.
/// "kâr" için kelime başı aranır; "karşı", "karar" yanlışlıkla yakalanmaz.
///
/// Varlıklar katalogdaki sembol ve adlarla, ayrıca günlük dildeki karşılıklarıyla ("Apple", "dolar", "THY") bulunur.
/// Kısa adlar tam kelime olarak aranır: "yen" Japon yeni sayılır ama "yeni simülasyon" sayılmaz.
///
/// Piyasa niyeti: tavsiye ya da piyasa hareketi soruluyor ama hiçbir varlık geçmiyorsa ("ne alayım", "bir hisse önerir
/// misin", "nereye yatırım yapayım", "hangisi iyi", "bugün öne çıkanlar"). Emir/komisyon kavramı geçen sorular
/// ("Hangi emir türünü önerirsin?", "Limit mi stop mu hangisi iyi?") genel bilgidir, piyasa özeti eklenmez.
/// Sıra: önce varlık (sembol varsa), sonra piyasa, sonra portföy.
/// </summary>
public static partial class NiyetSiniflandirici
{
    /// <summary>Bir mesajda en fazla bu kadar varlığın özeti eklenir (token tasarrufu).</summary>
    public const int EnFazlaVarlik = 2;

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Katalogdaki sembol ve adlara ek olarak kullanıcıların yazdığı karşılıklar (küçük harf).</summary>
    private static readonly Dictionary<string, string[]> EkAdlar = new()
    {
        ["THYAO"] = ["thy"],
        ["GARAN"] = ["garanti"],
        ["ASELS"] = ["aselsan"],
        ["EREGL"] = ["ereğli", "erdemir"],
        ["BIMAS"] = ["bim"],
        ["USDTRY"] = ["usd", "dolar", "doları", "dolara", "dolardan"],
        ["EURTRY"] = ["eur", "euro", "euroyu", "euroya", "eurodan", "avro"],
        ["GBPTRY"] = ["gbp", "sterlin", "sterlini"],
        ["CHFTRY"] = ["chf", "frank", "frangı"],
        ["JPYTRY"] = ["jpy", "yen"],
    };

    /// <summary>Her varlık için tek bir desen: (?&lt;!\w)(aapl|apple)(?:'\w*)?(?!\w) — kesme işaretli ek serbest ("AAPL'ı").</summary>
    private static readonly List<(string Sembol, Regex Desen)> VarlikDesenleri = VarlikKatalogu.Olustur()
        .Select(v =>
        {
            var adlar = new[] { v.Sembol.ToLower(Tr), v.Ad.ToLower(Tr) }
                .Concat(EkAdlar.GetValueOrDefault(v.Sembol, []))
                .Distinct()
                .OrderByDescending(a => a.Length)
                .Select(Regex.Escape);
            return (v.Sembol, new Regex($@"(?<!\w)(?:{string.Join("|", adlar)})(?:['’]\w*)?(?!\w)", RegexOptions.CultureInvariant));
        })
        .ToList();

    public static SoruNiyeti Siniflandir(string? mesaj)
    {
        if (string.IsNullOrWhiteSpace(mesaj))
            return SoruNiyeti.GenelBilgi;
        if (EmirIptaliMi(mesaj))
            return SoruNiyeti.EmirIptali;   // önce: "AAPL alış emrimi iptal et" yeni bir emir isteği değildir
        if (EmirNiyetiMi(mesaj))
            return SoruNiyeti.Emir;   // önce: "AAPL'yi 5 adet al" bir değerlendirme sorusu değil, emir isteğidir
        bool sembolVar = SembolleriBul(mesaj).Count > 0;
        if (DegerlendirmeIstiyorMu(mesaj) && sembolVar)
            return SoruNiyeti.Varlik;
        if (!sembolVar && PiyasaSorusuMu(mesaj))
            return SoruNiyeti.Piyasa;
        return PortfoyIfadesiVarMi(mesaj) ? SoruNiyeti.Portfoy : SoruNiyeti.GenelBilgi;
    }

    public static bool PortfoyleIlgiliMi(string? mesaj) => Siniflandir(mesaj) == SoruNiyeti.Portfoy;

    /// <summary>
    /// Mesaj genel bir tavsiye ya da piyasa hareketi soruyor mu? (Sembol kontrolü Siniflandir'dadır.)
    /// Emir türü, komisyon gibi kavram soruları sayılmaz.
    /// </summary>
    public static bool PiyasaSorusuMu(string? mesaj)
    {
        if (string.IsNullOrWhiteSpace(mesaj))
            return false;
        string kucuk = mesaj.ToLower(Tr);
        return PiyasaIfadesi().IsMatch(kucuk) && !KavramIfadesi().IsMatch(kucuk);
    }

    /// <summary>
    /// Mesaj bir emir verme isteği mi? Emir kipinde bir alım-satım fiili ("al", "sat", "satın al", "almak istiyorum")
    /// ya da "emir ver / alış emri gir" gibi bir ifade gerekir. Soru biçimleri emir sayılmaz: "AAPL alayım mı?",
    /// "5 adet alsam mı?" değerlendirme sorusu, "Limit emri nasıl verilir?" genel bilgidir.
    /// "düşerse", "çıkarsa", "şu fiyattan" gibi koşullar fiil ile birlikte geçtiğinde emrin türünü belirler.
    /// </summary>
    public static bool EmirNiyetiMi(string? mesaj)
    {
        if (string.IsNullOrWhiteSpace(mesaj))
            return false;
        string kucuk = mesaj.ToLower(Tr);
        return EmirIfadesi().IsMatch(kucuk) && !SoruIfadesi().IsMatch(kucuk);
    }

    /// <summary>
    /// Mesaj bir emir iptali isteği mi? "iptal et / edin / eder misin / etmek istiyorum" gerekir ve iptal edilecek şey
    /// belli olmalı: "emir/emrim/emirlerim" ya da bir varlık ("THYAO'yu iptal et"). Edilgen biçim ("iptal edilen
    /// emirlerim") ve kavram soruları ("Emir nasıl iptal edilir?", "İptal etmek ne demek?") sayılmaz.
    /// </summary>
    public static bool EmirIptaliMi(string? mesaj)
    {
        if (string.IsNullOrWhiteSpace(mesaj))
            return false;
        string kucuk = mesaj.ToLower(Tr);
        return IptalIfadesi().IsMatch(kucuk)
               && (EmirKelimesi().IsMatch(kucuk) || SembolleriBul(mesaj).Count > 0)
               && !KavramSorusu().IsMatch(kucuk);
    }

    /// <summary>Mesajda kullanıcının kendi portföyünü anlatan bir ifade var mı? (Varlık sorusunda da olabilir.)</summary>
    public static bool PortfoyIfadesiVarMi(string? mesaj) =>
        !string.IsNullOrWhiteSpace(mesaj) && PortfoyIfadesi().IsMatch(mesaj.ToLower(Tr));

    /// <summary>
    /// Portföy sorusu risk/yoğunlaşma/çeşitlilik soruyor mu? ("Portföyümde risk nerede yoğunlaşıyor?",
    /// "Hangi pozisyonda yoğunlaştım?"). Öyleyse asistan cevabın yanında risk grafiği kartını da gösterir.
    /// Sembol geçen, emir ya da piyasa sorusu sayılmaz: niyetin Portföy olması gerekir.
    /// </summary>
    public static bool RiskSorusuMu(string? mesaj) =>
        Siniflandir(mesaj) == SoruNiyeti.Portfoy && SembolleriBul(mesaj).Count == 0 && RiskIfadesi().IsMatch(mesaj!.ToLower(Tr));

    /// <summary>Mesaj bir tavsiye ya da değerlendirme istiyor mu? (al, sat, önerir misin, alayım mı, nasıl, iyi mi...)</summary>
    public static bool DegerlendirmeIstiyorMu(string? mesaj) =>
        !string.IsNullOrWhiteSpace(mesaj) && DegerlendirmeIfadesi().IsMatch(mesaj.ToLower(Tr));

    /// <summary>Mesajda geçen varlıkların sembolleri, mesajdaki sırasıyla ve tekrarsız. Hiçbiri yoksa boş liste.</summary>
    public static IReadOnlyList<string> SembolleriBul(string? mesaj)
    {
        if (string.IsNullOrWhiteSpace(mesaj))
            return [];
        string kucuk = mesaj.ToLower(Tr);
        return VarlikDesenleri
            .Select(v => (v.Sembol, Eslesme: v.Desen.Match(kucuk)))
            .Where(x => x.Eslesme.Success)
            .OrderBy(x => x.Eslesme.Index)
            .Select(x => x.Sembol)
            .ToList();
    }

    /// <summary>"10 adet", "2,5 lot", "3 tane" gibi bir miktar yazılmışsa onu döndürür; yoksa null.</summary>
    public static decimal? AdetBul(string? mesaj)
    {
        if (string.IsNullOrWhiteSpace(mesaj))
            return null;
        var m = AdetIfadesi().Match(mesaj.ToLower(Tr));
        return m.Success && decimal.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var adet) && adet > 0
            ? adet
            : null;
    }

    [GeneratedRegex(
        @"portf[öo]y|pozisyon|bakiye|nakit|zarar|\bk[âa]r(\b|d[ae]|[ıi]m|[ıi]n)|\brisk|a[ğg][ıi]rl[ıi]k|da[ğg][ıi]l[ıi]m|yo[ğg]unla[şs]" +
        @"|ne kadar|ka[çc] (adet|tane|lot)|emirlerim|emrim|emirim|bekleyen emir|hesab[ıi]m|simülasyonum|elimde|sahip oldu[ğg]um" +
        @"|ald[ıi][ğg][ıi]m|satt[ıi][ğg][ıi]m|i[şs]lemlerim|maliyetim|getirim",
        RegexOptions.CultureInvariant)]
    private static partial Regex PortfoyIfadesi();

    /// <summary>
    /// "al"/"sat" yalnızca alım-satım çekimleriyle sayılır (al, alayım, alsam, almalı, almamı, alınır...);
    /// "aldığım" gibi geçmiş zaman portföy sorusudur, burada sayılmaz.
    /// </summary>
    [GeneratedRegex(
        @"(?<!\w)(al|sat)(ay[ıi]m|sam|mal[ıi]|mam[ıi]?|mak|[ıi]n[ıi]r|[ıi]l[ıi]r|[ıi]r|al[ıi]m)?(?!\w)" +
        @"|(?<!\w)(al[ıi]m|sat[ıi]m)(?!\w)|öner|tavsiye|nas[ıi]l|iyi mi|mant[ıi]kl[ıi]|de[ğg]erlendir|yorumla|ne dersin|ne düşünüyorsun",
        RegexOptions.CultureInvariant)]
    private static partial Regex DegerlendirmeIfadesi();

    /// <summary>
    /// Genel tavsiye: "ne alayım/almalıyım/eklemeliyim", "nereye/neye yatırım", "hangisi iyi / hangisini alayım",
    /// "hangi hisse/varlık/döviz", "önerir misin", "öneri", "tavsiye", "bir hisse".
    /// Piyasa hareketi: "öne çıkan", "en çok yükselen/düşen/hareket eden", "piyasa nasıl / ne durumda / görünümü".
    /// </summary>
    [GeneratedRegex(
        @"\bne\s+(al(ay[ıi]m|mal[ıi]|sam|abilirim)|ekle(meli|sem|yeyim)|yapay[ıi]m)|\b(nereye|neye)\s+yat[ıi]r" +
        @"|\bhangi(si|sini|sine)\b.*\b(iyi|al\w*|yat[ıi]r\w*|mant[ıi]kl\w*|tercih\w*)" +
        @"|\bhangi\s+(hisse|varl[ıi]k|d[öo]viz|[şs]irket|yat[ıi]r[ıi]m)(?!\w*[ıiuü]m\b)" +   // "hangi hisselerim" portföy sorusudur
        @"|öner(ir|ebilir|ir\s+misin|sen)|öneri|tavsiye|\bbir\s+(hisse|varl[ıi]k)" +
        @"|öne\s+[çc][ıi]kan|en\s+[çc]ok\s+(y[üu]ksel|d[üu][şs]|hareket|kazan|kaybe)|\bpiyasa(lar)?\s+(nas[ıi]l|ne\s+durumda|g[öo]r[üu]n)",
        RegexOptions.CultureInvariant)]
    private static partial Regex PiyasaIfadesi();

    /// <summary>Uygulama kavramları: bunlar geçen tavsiye sorusu genel bilgidir ("Hangi emir türünü önerirsin?").</summary>
    [GeneratedRegex(@"\bemir|\bemri|\bemr|komisyon|\blimit|\bstop\b|piyasa\s+emr", RegexOptions.CultureInvariant)]
    private static partial Regex KavramIfadesi();

    /// <summary>Emir kipi: "al", "sat", "alın", "satın al", "almak/satmak istiyorum", "(alış/satış/limit/stop) emri ver".</summary>
    [GeneratedRegex(
        @"(?<!\w)(al|sat|al[ıi]n|sat[ıi]n)(?!\w)|(?<!\w)(al|sat)mak\s+isti(yorum|yoruz)" +
        @"|\bemi?r[iı]?\s+(ver|gir|olu[şs]tur)|\b(al[ıi][şs]|sat[ıi][şs]|limit|stop|piyasa)\s+emri\s+(ver|gir|a[çc])",
        RegexOptions.CultureInvariant)]
    private static partial Regex EmirIfadesi();

    /// <summary>Soru biçimleri: soru işareti, "mı/mi/mu/mü" eki ve "nasıl, nedir, ne demek, neden".</summary>
    [GeneratedRegex(
        @"\?|(?<!\w)m[ıiuü](y[ıiuü]m|s[ıiuü]n|y[ıiuü]z|s[ıiuü]n[ıiuü]z|d[ıiuü]r)?(?!\w)|\bnas[ıi]l\b|\bnedir\b|\bne\s+demek|\bneden\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex SoruIfadesi();

    /// <summary>"iptal et", "iptal edin", "iptal eder misin", "iptal etmek istiyorum"; edilgen "iptal edil..." hariç.</summary>
    [GeneratedRegex(@"\biptal\s+(?!edil)(et|ed)\w*", RegexOptions.CultureInvariant)]
    private static partial Regex IptalIfadesi();

    [GeneratedRegex(@"\bemi?r", RegexOptions.CultureInvariant)]
    private static partial Regex EmirKelimesi();

    [GeneratedRegex(@"\bnas[ıi]l\b|\bnedir\b|\bne\s+demek|\bneden\b|\bne\s+olur|\bne\s+zaman", RegexOptions.CultureInvariant)]
    private static partial Regex KavramSorusu();

    [GeneratedRegex(@"\brisk|yo[ğg]unla[şs]|konsantr|[çc]e[şs]itl", RegexOptions.CultureInvariant)]
    private static partial Regex RiskIfadesi();

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*(?:adet|tane|lot|hisse)", RegexOptions.CultureInvariant)]
    private static partial Regex AdetIfadesi();
}
