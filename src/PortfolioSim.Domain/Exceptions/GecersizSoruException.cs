namespace PortfolioSim.Domain.Exceptions;

/// <summary>Asistana gönderilen mesaj boşsa veya çok uzunsa fırlatılır; arayüz mesajı kullanıcıya gösterir.</summary>
public class GecersizSoruException : PortfoySimException
{
    public GecersizSoruException(string mesaj) : base(mesaj)
    {
    }
}
