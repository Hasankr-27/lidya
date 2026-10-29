using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Domain.Modeller;

/// <summary>
/// Bir hesabın bir varlıktan elinde tuttuğu miktar. Ortalama maliyet, kur farkı da kâr/zarara
/// yansısın diye HESAP para biriminde tutulur (örn. TRY hesapta AAPL'nin TL maliyeti).
/// </summary>
public class Pozisyon
{
    public int Id { get; private set; }
    public int HesapId { get; private set; }
    public Hesap Hesap { get; private set; } = null!;
    public int VarlikId { get; private set; }
    public Varlik Varlik { get; private set; } = null!;
    public decimal Adet { get; private set; }

    /// <summary>Birim başına ortalama maliyet, hesap para biriminde (komisyon dahil).</summary>
    public decimal OrtalamaMaliyet { get; private set; }

    /// <summary>Elimizdeki adedin toplam maliyeti, hesap para biriminde.</summary>
    public decimal ToplamMaliyet => Adet * OrtalamaMaliyet;

    // EF Core için parametresiz constructor.
    protected Pozisyon()
    {
    }

    public Pozisyon(Hesap hesap, Varlik varlik)
    {
        Hesap = hesap;
        Varlik = varlik;
    }

    /// <summary>Alışta adedi artırır ve ağırlıklı ortalama maliyeti yeniden hesaplar.</summary>
    /// <param name="adet">Alınan adet.</param>
    /// <param name="toplamTutar">Bu alış için ödenen toplam tutar (hesap para biriminde, komisyon dahil).</param>
    public void Arttir(decimal adet, decimal toplamTutar)
    {
        if (adet <= 0)
            throw new ArgumentException("Adet sıfırdan büyük olmalı.", nameof(adet));

        decimal yeniToplamMaliyet = ToplamMaliyet + toplamTutar;
        Adet += adet;
        OrtalamaMaliyet = yeniToplamMaliyet / Adet;
    }

    /// <summary>Satışta adedi azaltır. Ortalama maliyet satışta değişmez.</summary>
    public void Azalt(decimal adet)
    {
        if (adet <= 0)
            throw new ArgumentException("Adet sıfırdan büyük olmalı.", nameof(adet));
        if (adet > Adet)
            throw new YetersizPozisyonException(Varlik.Sembol, Adet, adet);

        Adet -= adet;
    }
}
