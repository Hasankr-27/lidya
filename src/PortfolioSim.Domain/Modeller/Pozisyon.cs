using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Domain.Modeller;

/// <summary>Bir hesabın bir varlıktan elinde tuttuğu miktar ve ortalama maliyeti.</summary>
public class Pozisyon
{
    public int Id { get; private set; }
    public int HesapId { get; private set; }
    public int VarlikId { get; private set; }
    public Varlik Varlik { get; private set; } = null!;
    public decimal Adet { get; private set; }
    public decimal OrtalamaMaliyet { get; private set; }

    // EF Core için parametresiz constructor.
    protected Pozisyon()
    {
    }

    public Pozisyon(Varlik varlik)
    {
        Varlik = varlik;
    }

    /// <summary>Alışta adedi artırır ve ağırlıklı ortalama maliyeti yeniden hesaplar.</summary>
    public void Arttir(decimal adet, decimal fiyat)
    {
        decimal toplamMaliyet = Adet * OrtalamaMaliyet + adet * fiyat;
        Adet += adet;
        OrtalamaMaliyet = toplamMaliyet / Adet;
    }

    /// <summary>Satışta adedi azaltır; eldekinden fazlası satılamaz.</summary>
    public void Azalt(decimal adet)
    {
        if (adet > Adet)
            throw new GecersizEmirException($"Yetersiz adet. Eldeki: {Adet}, satılmak istenen: {adet}.");
        Adet -= adet;
    }

    /// <summary>Güncel fiyata göre bu pozisyonun değeri.</summary>
    public decimal GuncelDeger() => Adet * Varlik.GuncelFiyat;
}
