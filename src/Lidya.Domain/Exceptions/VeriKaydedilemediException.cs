namespace Lidya.Domain.Exceptions;

/// <summary>Veritabanına yazma başarısız olduğunda fırlatılır; veritabanı değişmeden kalmıştır.</summary>
public class VeriKaydedilemediException : LidyaException
{
    public VeriKaydedilemediException(string mesaj, Exception? icHata = null) : base(mesaj, icHata)
    {
    }
}
