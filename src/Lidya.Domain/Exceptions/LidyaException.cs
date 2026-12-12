namespace Lidya.Domain.Exceptions;

/// <summary>
/// Uygulamanın kendi hatalarının ortak atası (soyut). Arayüz, "bizim kuralımızdan doğan" tüm
/// hataları tek bir catch ile yakalayıp kullanıcıya anlamlı mesaj gösterebilir.
/// </summary>
public abstract class LidyaException : Exception
{
    protected LidyaException(string mesaj) : base(mesaj)
    {
    }

    /// <summary>Asıl hatayı (örn. ağ hatası) içeride saklamak için.</summary>
    protected LidyaException(string mesaj, Exception? icHata) : base(mesaj, icHata)
    {
    }
}
