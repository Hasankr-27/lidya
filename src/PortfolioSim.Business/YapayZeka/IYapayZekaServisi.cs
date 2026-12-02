namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Yapay zeka cevap üreticisi. Gerçek model (GeminiServisi) ve çevrimdışı şablon servis (SahteYapayZekaServisi)
/// aynı arayüzü uygular; çağıran taraf hangisiyle konuştuğunu bilmek zorunda değildir (çok biçimlilik).
/// </summary>
public interface IYapayZekaServisi
{
    /// <summary>
    /// Son cevabı üreten servisin kullanıcıya gösterilecek adı: "Gemini" veya "Çevrimdışı yedek".
    /// Henüz cevap üretilmediyse, ilk cevabın hangi servisten gelmesi beklendiğini söyler.
    /// </summary>
    string AktifKaynak { get; }

    /// <param name="sistemTalimati">Modelin uyması gereken kurallar (bkz. SistemTalimati).</param>
    /// <param name="gecmis">Bağlam olarak gönderilecek önceki mesajlar (en eskiden yeniye).</param>
    /// <param name="kullaniciMesaji">Cevaplanacak yeni soru.</param>
    /// <param name="iptal">Kullanıcı vazgeçerse ya da pencere kapanırsa istek iptal edilir.</param>
    Task<string> CevapUretAsync(string sistemTalimati, List<SohbetMesaji> gecmis, string kullaniciMesaji, CancellationToken iptal);
}
