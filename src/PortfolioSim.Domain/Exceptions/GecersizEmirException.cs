namespace PortfolioSim.Domain.Exceptions;

/// <summary>Emir kurallara uymadığında (adet ≤ 0, bekleyen olmayan emri iptal etmek vb.) fırlatılır.</summary>
public class GecersizEmirException : Exception
{
    public GecersizEmirException(string mesaj) : base(mesaj)
    {
    }
}
