namespace Lidya.Domain.Exceptions;

/// <summary>İstenen kayıt (hesap, varlık, emir...) veritabanında yoksa fırlatılır.</summary>
public class KayitBulunamadiException : LidyaException
{
    public KayitBulunamadiException(string kayitTuru, object anahtar)
        : base($"{kayitTuru} bulunamadı: {anahtar}.")
    {
    }
}
