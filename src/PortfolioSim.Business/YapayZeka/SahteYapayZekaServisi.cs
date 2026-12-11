using System.Globalization;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// İnternete hiç çıkmayan, hazır şablonlarla cevap veren yapay zeka servisi.
/// Üç yerde kullanılır: testlerde, internetsiz demoda ve Gemini'ye ulaşılamadığında yedek olarak.
///
/// Soruda geçen anahtar kelimeye göre (limit, stop, komisyon...) önceden yazılmış açıklamayı döndürür.
/// Alım-satım tavsiyesi ya da fiyat tahmini isteyen sorulara tek cümlede "veremem, karar senin" der ve eldeki
/// verileri (varsa) gösterir; gerçek model de sistem talimatıyla aynı kurala uyar. Portföy sorusunda talimatta portföy özeti varsa, yorum yapmadan
/// özetin kendisini gösterir (sayılar zaten C# tarafında hesaplanmıştır).
/// </summary>
public class SahteYapayZekaServisi : IYapayZekaServisi, IYapilandirilmisYanitServisi
{
    public const string Ad = "Çevrimdışı yedek";

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Tavsiye veya tahmin isteği sayılan ifadeler (küçük harfle).</summary>
    private static readonly string[] TavsiyeIfadeleri =
    {
        "almalı", "satmalı", "alayım mı", "satayım mı", "alsam mı", "satsam mı", "alınır mı", "satılır mı",
        "tavsiye", "öner", "yükselir mi", "düşer mi", "artar mı", "azalır mı", "tahmin",
    };

    /// <summary>Tavsiye isteğine verilen tek cümlelik cevap; ardından veriler gelir.</summary>
    public const string TavsiyeCumlesi = "Alım-satım tavsiyesi veremem ve fiyat tahmini yapmam; karar sana ait.";

    /// <summary>Talimata eklenebilen veri bölümlerinin başlıkları; en önce geçenin başından itibaren veri sayılır.</summary>
    private static readonly string[] VeriBasliklari =
        { PortfoyOzetiUreticisi.Baslik, VarlikOzetiUreticisi.Baslik, PiyasaGorunumuUreticisi.Baslik };

    /// <summary>Piyasa görünümünden sonra sorulan soru: kullanıcı incelemek istediği varlığı seçsin.</summary>
    public const string IncelemeSorusu = "Hangi varlığı ayrıntılı incelemek istersin?";

    private readonly string _komisyonMetni;
    private readonly Func<string, string>? _emirJsonu;

    /// <param name="komisyonOrani">Komisyon şablonunda gösterilecek oran (0.001 = binde 1).</param>
    /// <param name="emirJsonu">
    /// Testler için: emir cümlesine verilecek JSON'u dışarıdan belirler (ör. eksik ya da tutarsız alanlı bir "model yanıtı").
    /// Verilmezse cümle kurallarla ayıklanır (KuralTabanliEmirAyiklayici).
    /// </param>
    public SahteYapayZekaServisi(decimal komisyonOrani = 0.001m, Func<string, string>? emirJsonu = null)
    {
        _komisyonMetni = SistemTalimati.KomisyonMetni(komisyonOrani);
        _emirJsonu = emirJsonu;
    }

    public string AktifKaynak => Ad;

    /// <summary>Emir cümlesinden şemaya uygun JSON: internete çıkmadan, kurallarla (ya da testte verilen yanıtla).</summary>
    public Task<string> JsonUretAsync(string sistemTalimati, string kullaniciMesaji, string sema, CancellationToken iptal)
    {
        iptal.ThrowIfCancellationRequested();
        return Task.FromResult(_emirJsonu?.Invoke(kullaniciMesaji) ?? KuralTabanliEmirAyiklayici.JsonUret(kullaniciMesaji));
    }

    public Task<string> CevapUretAsync(string sistemTalimati, List<SohbetMesaji> gecmis, string kullaniciMesaji, CancellationToken iptal)
    {
        iptal.ThrowIfCancellationRequested();
        return Task.FromResult(SablonSec(kullaniciMesaji, sistemTalimati));
    }

    /// <summary>Soruya uyan şablonu seçer. Tavsiye kontrolü önce yapılır: "limit emriyle THYAO almalı mıyım?" reddedilir.</summary>
    private string SablonSec(string soru, string sistemTalimati)
    {
        string s = soru.ToLower(Tr);

        // Talimata eklenmiş veri (portföy/varlık/piyasa özeti) varsa, yorum yapılmadan aynen gösterilir.
        string? veri = VeriBolumu(sistemTalimati);
        bool piyasa = veri?.Contains(PiyasaGorunumuUreticisi.Baslik, StringComparison.Ordinal) == true;
        string ek = piyasa ? Environment.NewLine + Environment.NewLine + IncelemeSorusu : "";

        // Tavsiye isteği: tek cümlede "tavsiye vermiyorum, karar senin", ardından eldeki veriler (uzun ret paragrafı yok).
        if (TavsiyeIfadeleri.Any(s.Contains) || (piyasa && NiyetSiniflandirici.DegerlendirmeIstiyorMu(soru)))
            return veri is null
                ? TavsiyeCumlesi + " İstersen emir türlerini, komisyonu ya da kâr/zararın nasıl hesaplandığını açıklayabilirim."
                : TavsiyeCumlesi + " Elimdeki veriler şöyle:" + Environment.NewLine + Environment.NewLine + veri + ek;

        // Piyasa hareketi sorusu ("Bugün öne çıkanlar"): ret cümlesi gerekmez, görünüm aynen gösterilir.
        if (piyasa && veri is not null)
            return "Çevrimdışı yedek moddayım, bu yüzden yorum yapamıyorum. Piyasa görünümü şöyle:" +
                   Environment.NewLine + Environment.NewLine + veri + ek;

        // Portföy sorusu: AsistanServisi özeti talimata eklediyse, yorum yapmadan özetin kendisi gösterilir.
        if (veri is not null)
            return "Çevrimdışı yedek moddayım, bu yüzden yorum yapamıyorum. Simülasyonunun güncel özeti şöyle:" +
                   Environment.NewLine + Environment.NewLine + veri;

        if (NiyetSiniflandirici.PortfoyleIlgiliMi(soru))
            return "Portföy verilerine şu an ulaşamıyorum. Simülasyon yüklendikten sonra tekrar sorabilirsin.";

        if (s.Contains("limit"))
            return "Limit emri, fiyatı senin belirlediğin bir sınırda işlem yapmak için kullanılır. " +
                   "Alışta fiyat limit fiyatına veya altına inince, satışta limit fiyatına veya üstüne çıkınca gerçekleşir. " +
                   "Fiyat o seviyeye hiç gelmezse emir bekler.";

        if (s.Contains("stop"))
            return "Stop emri, fiyat belirli bir seviyeyi geçince devreye girer. En sık kullanımı zararı sınırlamaktır: " +
                   "satış stop emri, fiyat stop fiyatına veya altına düşünce gerçekleşir. " +
                   "Alış stop emri ise fiyat stop fiyatına veya üstüne çıkınca gerçekleşir.";

        if (s.Contains("komisyon"))
            return "Komisyon, " + _komisyonMetni + " Örneğin 10.000 TL'lik bir alışta komisyon tutarı bu orana göre hesaplanıp maliyete eklenir.";

        if (s.Contains("piyasa emri") || s.Contains("piyasa emir"))
            return "Piyasa emri hemen, o anki fiyattan gerçekleşir. Fiyat koşulu yoktur; hızlıdır ama fiyatı sen seçmezsin.";

        return "Şu an çevrimdışı yedek moddayım, bu yüzden yalnızca hazır konuları açıklayabiliyorum: " +
               "piyasa, limit ve stop emirleri, komisyon ve portföy özetin. Bu konulardan birini sorabilirsin.";
    }

    /// <summary>Sistem talimatında AsistanServisi'nin eklediği veri bölümü (yoksa null).</summary>
    private static string? VeriBolumu(string sistemTalimati)
    {
        int bas = VeriBasliklari
            .Select(b => sistemTalimati.IndexOf(b, StringComparison.Ordinal))
            .Where(i => i >= 0)
            .DefaultIfEmpty(-1)
            .Min();
        return bas >= 0 ? sistemTalimati[bas..] : null;
    }
}
