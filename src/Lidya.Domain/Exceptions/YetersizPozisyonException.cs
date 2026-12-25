namespace Lidya.Domain.Exceptions;

/// <summary>Satışta, eldeki adetten fazlası satılmak istendiğinde fırlatılır.</summary>
public class YetersizPozisyonException : LidyaException
{
    public string Sembol { get; }
    public decimal MevcutAdet { get; }
    public decimal IstenenAdet { get; }

    public YetersizPozisyonException(string sembol, decimal mevcutAdet, decimal istenenAdet)
        : this(sembol, mevcutAdet, istenenAdet,
            $"{sembol} için yetersiz pozisyon. Eldeki: {mevcutAdet}, satılmak istenen: {istenenAdet}.")
    {
    }

    /// <summary>Alt sınıflar kendi (daha açıklayıcı) mesajını verir.</summary>
    protected YetersizPozisyonException(string sembol, decimal mevcutAdet, decimal istenenAdet, string mesaj)
        : base(mesaj)
    {
        Sembol = sembol;
        MevcutAdet = mevcutAdet;
        IstenenAdet = istenenAdet;
    }
}
