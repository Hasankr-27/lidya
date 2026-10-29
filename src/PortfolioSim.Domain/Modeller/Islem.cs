using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Domain.Modeller;

/// <summary>Gerçekleşmiş bir emrin kaydı (işlem geçmişi).</summary>
public class Islem
{
    public int Id { get; private set; }
    public int EmirId { get; private set; }
    public Emir Emir { get; private set; } = null!;
    public int HesapId { get; private set; }
    public Hesap Hesap { get; private set; } = null!;
    public int VarlikId { get; private set; }
    public Varlik Varlik { get; private set; } = null!;
    public EmirYonu Yon { get; private set; }
    public decimal Adet { get; private set; }

    /// <summary>Gerçekleşme fiyatı, VARLIĞIN para biriminde (örn. AAPL için USD).</summary>
    public decimal Fiyat { get; private set; }

    /// <summary>Adet × fiyat, HESAP para birimine çevrilmiş brüt tutar.</summary>
    public decimal Tutar { get; private set; }

    /// <summary>Komisyon, hesap para biriminde (yoksa 0).</summary>
    public decimal Komisyon { get; private set; }

    /// <summary>Gerçekleşme zamanı, UTC. Ekranda göstermek için ToLocalTime() kullanılır.</summary>
    public DateTime Zaman { get; private set; }

    /// <summary>Hesaba etkisi: alışta ödenen (tutar + komisyon), satışta alınan (tutar - komisyon).</summary>
    public decimal NetTutar => Yon == EmirYonu.Al ? Tutar + Komisyon : Tutar - Komisyon;

    // EF Core için parametresiz constructor.
    protected Islem()
    {
    }

    public Islem(Emir emir, decimal fiyat, decimal tutar, decimal komisyon)
    {
        Emir = emir;
        Hesap = emir.Hesap;
        Varlik = emir.Varlik;
        Yon = emir.Yon;
        Adet = emir.Adet;
        Fiyat = fiyat;
        Tutar = tutar;
        Komisyon = komisyon;
        Zaman = DateTime.UtcNow;
    }
}
