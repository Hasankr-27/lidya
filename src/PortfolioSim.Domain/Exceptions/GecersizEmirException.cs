namespace PortfolioSim.Domain.Exceptions;

/// <summary>Emir kurallara uymadığında (adet ≤ 0, sonuçlanmış emri iptal etmek vb.) fırlatılır.</summary>
public class GecersizEmirException : PortfoySimException
{
    public GecersizEmirException(string mesaj) : base(mesaj)
    {
    }
}
