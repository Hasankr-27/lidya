using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Domain.Modeller;

/// <summary>Gerçekleşmiş bir alım veya satımın kaydı (geçmiş işlemler).</summary>
public class Islem
{
    public int Id { get; private set; }
    public int EmirId { get; private set; }
    public int HesapId { get; private set; }
    public Hesap Hesap { get; private set; } = null!;
    public int VarlikId { get; private set; }
    public Varlik Varlik { get; private set; } = null!;
    public EmirYonu Yon { get; private set; }
    public decimal Adet { get; private set; }
    public decimal Fiyat { get; private set; }
    public DateTime Zaman { get; private set; }

    /// <summary>Hesaplanan değer; veritabanında ayrıca saklanmaz.</summary>
    public decimal Tutar => Adet * Fiyat;

    // EF Core için parametresiz constructor.
    protected Islem()
    {
    }

    public Islem(Hesap hesap, Varlik varlik, EmirYonu yon, decimal adet, decimal fiyat)
    {
        Hesap = hesap;
        Varlik = varlik;
        Yon = yon;
        Adet = adet;
        Fiyat = fiyat;
        Zaman = DateTime.Now;
    }
}
