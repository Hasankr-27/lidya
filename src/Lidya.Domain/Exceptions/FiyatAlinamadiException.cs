namespace Lidya.Domain.Exceptions;

/// <summary>
/// Bir varlığın fiyatı alınamadığında fırlatılır (katalog dışı sembol, ağ hatası, bozuk yanıt...).
/// Asıl hata varsa InnerException olarak saklanır.
/// </summary>
public class FiyatAlinamadiException : LidyaException
{
    public string Sembol { get; }

    public FiyatAlinamadiException(string sembol, string neden, Exception? icHata = null)
        : base($"{sembol} fiyatı alınamadı: {neden}", icHata)
    {
        Sembol = sembol;
    }
}
