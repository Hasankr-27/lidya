using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Gecmis;

/// <summary>Bir varlığın günlük fiyatı eksik olan günleri.</summary>
public sealed record EksikGunler(Varlik Varlik, IReadOnlyList<DateOnly> Gunler);

/// <summary>
/// Geçmiş günlük fiyat kaynağı (TCMB arşivi, Finnhub mum verisi, simüle geçmiş). GecmisDoldurucu hangi varlığın
/// hangi günleri eksikse bunları kaynağa sorar; kaynak bulabildiklerini döner. Çok biçimlilik: doldurucu
/// kaynakların hangisi olduğunu bilmez, hepsini aynı arayüzle çağırır.
///
/// Sözleşme: kaynak kendi hatalarını (ağ, 404, yetki yok, bozuk veri) YUTAR ve <paramref name="gunluk"/>'e yazar;
/// bulamadığı günü atlar. Yalnızca iptal (uygulama kapanırken) dışarı yansır.
/// </summary>
public interface IGecmisFiyatKaynagi
{
    /// <summary>Veritabanına yazılacak kaynak adı ("TCMB", "Finnhub", "Simüle geçmiş").</summary>
    string Ad { get; }

    /// <summary>Bu kaynak bu varlığın geçmişini verebilir mi? (Örn. TCMB yalnızca TL karşısındaki dövizler.)</summary>
    bool Destekler(Varlik varlik);

    Task<IReadOnlyList<FiyatKaydi>> GetirAsync(IReadOnlyList<EksikGunler> istekler, ICollection<string> gunluk,
        CancellationToken iptal = default);
}
