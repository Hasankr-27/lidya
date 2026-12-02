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
}
