namespace PortfolioSim.Domain.Exceptions;

/// <summary>
/// Dış fiyat kaynağının istek sınırı aşıldığında fırlatılır (sunucu HTTP 429 döndü ya da kendi hız
/// sınırlayıcımız isteği durdurdu). FiyatAlinamadiException'dan türer: çağıran taraf ikisini aynı
/// şekilde yakalayıp simülasyona düşebilir, isterse bu özel durumu ayrıca ele alır.
/// </summary>
public class HizSiniriAsildiException : FiyatAlinamadiException
{
    /// <summary>Yeniden denemeden önce beklenmesi gereken süre.</summary>
    public TimeSpan Bekleme { get; }

    public HizSiniriAsildiException(string sembol, string neden, TimeSpan bekleme)
        : base(sembol, neden)
    {
        Bekleme = bekleme;
    }
}
