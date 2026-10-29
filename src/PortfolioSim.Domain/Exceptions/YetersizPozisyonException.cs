namespace PortfolioSim.Domain.Exceptions;

/// <summary>Satışta, eldeki adetten fazlası satılmak istendiğinde fırlatılır.</summary>
public class YetersizPozisyonException : PortfoySimException
{
    public string Sembol { get; }
    public decimal MevcutAdet { get; }
    public decimal IstenenAdet { get; }

    public YetersizPozisyonException(string sembol, decimal mevcutAdet, decimal istenenAdet)
        : base($"{sembol} için yetersiz pozisyon. Eldeki: {mevcutAdet}, satılmak istenen: {istenenAdet}.")
    {
        Sembol = sembol;
        MevcutAdet = mevcutAdet;
        IstenenAdet = istenenAdet;
    }
}
