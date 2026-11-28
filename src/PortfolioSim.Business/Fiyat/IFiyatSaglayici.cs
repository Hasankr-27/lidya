using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Fiyat;

/// <summary>
/// Fiyat kaynağının sözleşmesi. Bugün simüle fiyat, ileride gerçek API (Finnhub vb.) aynı arayüzü uygular;
/// EmirMotoru ve PortfoyHesaplayici hangi kaynağın kullanıldığını bilmez.
/// Asenkron (Task) çünkü gerçek kaynaklar internetten veri çeker.
/// </summary>
public interface IFiyatSaglayici
{
    /// <summary>Kaynağın okunabilir adı (günlükte ve arayüzde "fiyat nereden geldi?" sorusunun cevabı).</summary>
    string KaynakAdi { get; }

    /// <summary>Varlığın güncel fiyatı, VARLIĞIN para biriminde (AAPL için USD, THYAO için TRY).</summary>
    Task<decimal> GuncelFiyatAlAsync(Varlik varlik);
}
