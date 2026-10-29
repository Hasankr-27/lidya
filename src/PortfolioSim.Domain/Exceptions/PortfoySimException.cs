namespace PortfolioSim.Domain.Exceptions;

/// <summary>
/// Uygulamanın kendi hatalarının ortak atası (soyut). Arayüz, "bizim kuralımızdan doğan" tüm
/// hataları tek bir catch ile yakalayıp kullanıcıya anlamlı mesaj gösterebilir.
/// </summary>
public abstract class PortfoySimException : Exception
{
    protected PortfoySimException(string mesaj) : base(mesaj)
    {
    }
}
