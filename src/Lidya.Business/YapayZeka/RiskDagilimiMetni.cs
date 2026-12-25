using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Lidya.Business.Portfoy;
using static Lidya.Business.YapayZeka.OzetBicimi;

namespace Lidya.Business.YapayZeka;

/// <summary>Risk sorusunda modele giden veri: portföy özeti + risk dağılımı, ikisi de AYNI anlık özetten hesaplanmış.</summary>
/// <param name="Metin">Talimata eklenen metin (PORTFÖY ÖZETİ + RİSK DAĞILIMI).</param>
/// <param name="Risk">Grafik kartının çizdiği sayılar.</param>
public sealed record PortfoyRiskDegerlendirmesi(string Metin, RiskDagilimi Risk);

/// <summary>
/// RiskDagilimi'ni metne çevirir ve modelin cevabını denetler:
///   - <see cref="MetneCevir"/>: Gemini'ye giden bölüm. Model hesap yapmaz, yalnızca bu rakamları yorumlar.
///   - <see cref="CevrimdisiOzet"/>: Gemini'ye ulaşılamazsa grafiğin yanında gösterilen, koddan yazılmış özet.
///   - <see cref="YuzdelerUyumluMu"/> ve <see cref="TavsiyeIceriyorMu"/>: modelin cevabında verilmeyen bir yüzde ya da
///     "azaltmalısın" gibi bir tavsiye varsa cevap gösterilmez, yerine koddan özet konur (bkz. AsistanServisi).
/// </summary>
public static partial class RiskDagilimiMetni
{
    /// <summary>Bölümün başlığı.</summary>
    public const string Baslik = "RİSK DAĞILIMI";

    /// <summary>Modelin cevabı yerine koddan özet gösterildiğinde mesajın kaynağı.</summary>
    public const string KodOzetiKaynagi = "Koddan özet";

    /// <summary>Gemini'ye giden bölüm: rakamlar ve uyulacak kurallar.</summary>
    public static string MetneCevir(RiskDagilimi r)
    {
        string pb = r.HesapParaBirimi.ToString();
        var s = new StringBuilder();
        s.AppendLine($"{Baslik} (kullanıcı cevabının yanında bu rakamlarla çizilmiş bir halka ve bir çubuk grafik görüyor)");
        s.AppendLine($"Yüzdeler toplam portföy değerine (nakit dahil, {Tutar(r.ToplamDeger, pb)}) göredir.");
        s.AppendLine("Pozisyon ağırlıkları: " + AgirlikListesi(r, " | "));
        s.AppendLine($"Para birimine göre dağılım (nakit {pb} sayılır; döviz pozisyonu çiftin ilk para birimine sayılır, " +
                     "ör. EURTRY → EUR): " + BirimListesi(r, " | "));
        s.AppendLine(r.EnBuyukPozisyon is { } en
            ? $"En büyük pozisyon: {en.Sembol}, portföydeki payı {en.AgirlikMetni}."
            : "En büyük pozisyon: yok (portföyün tamamı nakit).");
        s.Append("Bu soruda şu kurallara uy: Yalnızca bu bölümdeki yüzdeleri, yazıldığı gibi, virgülden sonraki basamağıyla kullan (yuvarlama, " +
                 "toplama ya da yeni yüzde hesaplama yapma). 3-5 cümlede yoğunlaşmanın nerede olduğunu anlat: en büyük pozisyon, " +
                 "para birimi dağılımı, nakit payı. Ne yapılması gerektiğini SÖYLEME: satmayı, azaltmayı, artırmayı, " +
                 "çeşitlendirmeyi, yeniden dengelemeyi ya da herhangi bir alım-satımı önerme.");
        return s.ToString();
    }

    /// <summary>
    /// Koddan yazılan kısa özet: Gemini'ye ulaşılamadığında ya da cevabı rakamlarla uyuşmadığında grafiğin yanında görünür.
    /// Yorum ve tavsiye içermez; yalnızca grafikteki rakamları sırayla söyler.
    /// </summary>
    /// <param name="giris">İlk cümle (neden koddan özet gösterildiği).</param>
    public static string CevrimdisiOzet(RiskDagilimi r, string giris = "Çevrimdışı yedek moddayım, yorum yapamıyorum; grafikteki rakamlar şöyle:")
    {
        string pb = r.HesapParaBirimi.ToString();
        var s = new StringBuilder();
        s.AppendLine(giris);
        s.AppendLine(r.EnBuyukPozisyon is { } en
            ? $"• En büyük pozisyon: {en.Sembol}, portföydeki payı {en.AgirlikMetni}."
            : "• Pozisyon yok; portföyün tamamı nakit.");
        s.AppendLine("• Pozisyon ağırlıkları: " + AgirlikListesi(r, " · "));
        s.AppendLine($"• Para birimi dağılımı (nakit {pb} sayılır): " + BirimListesi(r, " · "));
        s.Append($"Yüzdeler toplam portföy değerine (nakit dahil, {Tutar(r.ToplamDeger, pb)}) göredir. Yatırım tavsiyesi değildir.");
        return s.ToString();
    }

    private static string AgirlikListesi(RiskDagilimi r, string ayrac) => string.Join(ayrac,
        r.Pozisyonlar.Select(p => $"{p.Sembol} {p.AgirlikMetni}").Append($"{RiskDagilimi.NakitAdi} {r.NakitAgirligiMetni}"));

    private static string BirimListesi(RiskDagilimi r, string ayrac) =>
        string.Join(ayrac, r.ParaBirimleri.Select(b => $"{b.ParaBirimi} {b.AgirlikMetni}"));

    // ================= Cevap denetimi =================

    /// <summary>
    /// Cevaptaki her yüzde, modele verilen metinde de geçiyor mu? "%23", "23,4%", "yüzde 23,4" biçimleri okunur;
    /// işaret (+/-) yok sayılır. Model bir yüzdeyi yuvarlar ya da kendisi hesaplarsa false döner.
    /// </summary>
    public static bool YuzdelerUyumluMu(string cevap, string verilenMetin)
    {
        var izinli = Yuzdeler(verilenMetin).ToHashSet();
        return Yuzdeler(cevap).All(izinli.Contains);
    }

    /// <summary>Metindeki yüzdeler (mutlak değer, ör. 23,4 → 23.4).</summary>
    public static IEnumerable<decimal> Yuzdeler(string metin) =>
        YuzdeIfadesi().Matches(metin)
            .Select(m => m.Groups["a"].Success ? m.Groups["a"].Value : m.Groups["b"].Success ? m.Groups["b"].Value : m.Groups["c"].Value)
            .Select(d => decimal.Parse(d.Replace(".", "").Replace(',', '.'), CultureInfo.InvariantCulture));

    /// <summary>
    /// Cevap ne yapılacağını söylüyor mu? ("azaltmalısın", "çeşitlendirmelisiniz", "öneririm", "tavsiye ederim", "iyi olur").
    /// Yalnızca yoğunlaşmayı anlatan cümleler ("ağırlık AAPL'de toplanıyor") yakalanmaz.
    /// </summary>
    public static bool TavsiyeIceriyorMu(string cevap) => TavsiyeIfadesi().IsMatch(cevap.ToLower(Tr));

    // Ondalık ayraç virgül (Türkçe); binlik nokta yalnızca 3 haneli gruplarla. "%12,5" | "12,5 %" | "yüzde 12,5"
    [GeneratedRegex(@"%\s*[+\-−]?(?<a>\d{1,3}(?:\.\d{3})*(?:,\d+)?|\d+(?:,\d+)?)|(?<b>\d+(?:,\d+)?)\s*%|yüzde\s+(?<c>\d+(?:,\d+)?)",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex YuzdeIfadesi();

    // "-malı/-meli" kipi (azaltmalı, azaltmalısın, çeşitlendirmelisiniz) ve açık öneri kalıpları.
    [GeneratedRegex(@"\w(?:mal[ıi]|meli)(?:s[ıi]n(?:[ıi]z)?|y[ıi]z)?\b|öneri(?:ri|yoru)m|tavsiye\s+eder|iyi\s+olur|düşünebilir",
        RegexOptions.CultureInvariant)]
    private static partial Regex TavsiyeIfadesi();
}
