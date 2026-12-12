using Lidya.Business.Servisler;

namespace Lidya.UI;

/// <summary>
/// "Simülasyonlar" penceresinin ana formdan istediği işlemler. Pencere veritabanını bilmez; ana form bu
/// işlemleri Business katmanına (HesapServisi) iletir, veritabanı kilidini alır ve ekranı tazeler.
/// Böylece pencere test edilebilir ve tek sorumluluğu kalır: göstermek ve kullanıcıya sormak.
/// </summary>
public interface ISimulasyonIslemleri
{
    /// <summary>Ana ekranda şu an açık olan simülasyon.</summary>
    int AcikHesapId { get; }

    Task<IReadOnlyList<SimulasyonOzeti>> OzetleriGetirAsync();

    /// <summary>Kural ihlalinde (boş ad, aynı ad) LidyaException fırlatır.</summary>
    Task AdDegistirAsync(int hesapId, string yeniAd);

    /// <summary>Silinemiyorsa nedeni (örn. son kalan simülasyon), silinebiliyorsa null.</summary>
    Task<string?> SilmeEngeliAsync(int hesapId);

    /// <summary>Simülasyonu ilişkili kayıtlarıyla siler; açık olan silindiyse ana ekran başka simülasyona geçer.</summary>
    Task SilAsync(int hesapId);
}
