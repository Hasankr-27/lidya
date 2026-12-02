using System.Globalization;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// İnternete hiç çıkmayan, hazır şablonlarla cevap veren yapay zeka servisi.
/// Üç yerde kullanılır: testlerde, internetsiz demoda ve Gemini'ye ulaşılamadığında yedek olarak.
///
/// Soruda geçen anahtar kelimeye göre (limit, stop, komisyon...) önceden yazılmış açıklamayı döndürür.
/// Alım-satım tavsiyesi ya da fiyat tahmini isteyen sorulara kibarca "veremem" der; gerçek model de
/// sistem talimatıyla aynı kurala uyar. Portföy sorusunda talimatta portföy özeti varsa, yorum yapmadan
/// özetin kendisini gösterir (sayılar zaten C# tarafında hesaplanmıştır).
/// </summary>
public class SahteYapayZekaServisi : IYapayZekaServisi
{
    public const string Ad = "Çevrimdışı yedek";

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Tavsiye veya tahmin isteği sayılan ifadeler (küçük harfle).</summary>
    private static readonly string[] TavsiyeIfadeleri =
    {
        "almalı", "satmalı", "alayım mı", "satayım mı", "alsam mı", "satsam mı", "alınır mı", "satılır mı",
        "tavsiye", "öner", "yükselir mi", "düşer mi", "artar mı", "azalır mı", "tahmin",
    };

    private readonly string _komisyonMetni;

    /// <param name="komisyonOrani">Komisyon şablonunda gösterilecek oran (0.001 = binde 1).</param>
    public SahteYapayZekaServisi(decimal komisyonOrani = 0.001m)
    {
        _komisyonMetni = SistemTalimati.KomisyonMetni(komisyonOrani);
    }

    public string AktifKaynak => Ad;

    public Task<string> CevapUretAsync(string sistemTalimati, List<SohbetMesaji> gecmis, string kullaniciMesaji, CancellationToken iptal)
    {
        iptal.ThrowIfCancellationRequested();
        return Task.FromResult(SablonSec(kullaniciMesaji, sistemTalimati));
    }

    /// <summary>Soruya uyan şablonu seçer. Tavsiye kontrolü önce yapılır: "limit emriyle THYAO almalı mıyım?" reddedilir.</summary>
    private string SablonSec(string soru, string sistemTalimati)
    {
        string s = soru.ToLower(Tr);

        if (TavsiyeIfadeleri.Any(s.Contains))
            return "Alım-satım tavsiyesi veremem ve fiyat tahmini yapamam; bu bir eğitim simülatörüdür. " +
                   "İstersen emir türlerini, komisyonu ya da kâr/zararın nasıl hesaplandığını açıklayabilirim.";

        // Portföy sorusu: AsistanServisi özeti talimata eklediyse, yorum yapmadan özetin kendisi gösterilir.
        int ozetBasi = sistemTalimati.IndexOf(PortfoyOzetiUreticisi.Baslik, StringComparison.Ordinal);
        if (ozetBasi >= 0)
            return "Çevrimdışı yedek moddayım, bu yüzden yorum yapamıyorum. Simülasyonunun güncel özeti şöyle:" +
                   Environment.NewLine + Environment.NewLine + sistemTalimati[ozetBasi..];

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
}
