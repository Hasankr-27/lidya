namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Serbest metin yerine yalnızca verilen şemaya uyan JSON döndüren yapay zeka servisi.
/// Doğal dille emir verirken kullanılır: model cümleden alanları (sembol, yön, tür, adet, fiyat) çıkarır,
/// ama karar ve doğrulama tamamen C# tarafındadır (bkz. EmirTaslagiAyiklayici).
///
/// Gemini (GeminiServisi) şemayı API'ye "responseSchema" olarak verir; çevrimdışı yedek (SahteYapayZekaServisi)
/// aynı JSON'u kurallarla üretir. Çağıran taraf hangisiyle konuştuğunu bilmez (çok biçimlilik).
/// </summary>
public interface IYapilandirilmisYanitServisi
{
    /// <summary>Son yanıtı üreten servisin adı ("Gemini" veya "Çevrimdışı yedek").</summary>
    string AktifKaynak { get; }

    /// <param name="sistemTalimati">Modelin uyacağı kurallar (ne çıkarılacak, belirsizse ne yapılacak).</param>
    /// <param name="kullaniciMesaji">Kullanıcının serbest cümlesi.</param>
    /// <param name="sema">Yanıtın uyması gereken JSON şeması (Gemini şema biçiminde).</param>
    /// <returns>Ham JSON metni. Geçerli olduğu varsayılmaz; çağıran taraf çözer ve doğrular.</returns>
    Task<string> JsonUretAsync(string sistemTalimati, string kullaniciMesaji, string sema, CancellationToken iptal);
}
