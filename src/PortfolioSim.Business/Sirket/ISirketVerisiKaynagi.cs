using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Sirket;

/// <summary>
/// Şirket verisi kaynağı (haberler, analist görünümü, temel veriler). Gerçek kaynak: FinnhubSirketVerisiKaynagi.
/// Sözleşme: hata FIRLATMAZ (iptal hariç). Alınamayan her uç kendi nedeniyle <see cref="UcSonucu{T}"/> içinde döner;
/// böylece uygulama çökmez, asistan "bu veriye ulaşamadım" der.
/// </summary>
public interface ISirketVerisiKaynagi
{
    Task<SirketVerisi> GetirAsync(Varlik varlik, CancellationToken iptal = default);

    /// <summary>
    /// Yalnızca analist görünümü (piyasa görünümü özeti için: beş hissenin tüm uçları yerine yalnızca bu uç).
    /// Varsayılan uygulama tüm veriyi getirip analist kısmını alır; Finnhub tek uca istek atar.
    /// </summary>
    async Task<UcSonucu<AnalistGorunumu>> AnalistGetirAsync(Varlik varlik, CancellationToken iptal = default) =>
        (await GetirAsync(varlik, iptal)).Analist;
}
