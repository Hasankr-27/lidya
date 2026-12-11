namespace PortfolioSim.Business.Fiyat;

/// <summary>
/// Uygulamanın tek HttpClient'ını aynı ayarlarla kurar (arayüz ve konsol demosu bunu kullanır).
/// HttpClient uygulama boyunca BİR kez oluşturulup paylaşılır; her istekte yenisini açmak soketleri tüketir.
/// </summary>
public static class HttpIstemcisi
{
    /// <summary>
    /// Bir yanıtın belleğe alınabilecek en büyük boyutu (5 MB). Kullandığımız uçların yanıtları birkaç yüz KB'ı geçmez;
    /// beklenmedik derecede büyük bir yanıt belleği şişirmesin diye sınırlanır. Aşılırsa HttpRequestException fırlar,
    /// kaynaklar bunu zaten "bağlantı hatası" olarak yakalayıp simülasyona / çevrimdışı yedeğe düşer.
    /// </summary>
    public const long EnBuyukYanitBoyutu = 5 * 1024 * 1024;

    /// <param name="isleyici">Testlerde sahte HTTP işleyicisi; verilmezse gerçek ağ kullanılır.</param>
    public static HttpClient Olustur(HttpMessageHandler? isleyici = null)
    {
        var http = isleyici is null ? new HttpClient() : new HttpClient(isleyici);
        http.MaxResponseContentBufferSize = EnBuyukYanitBoyutu;
        return http;
    }
}
