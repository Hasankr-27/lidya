using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Domain.Modeller;

/// <summary>
/// Alınıp satılabilen bir varlık (örn. AAPL hissesi veya USDTRY döviz çifti).
/// Fiyatı burada tutulmaz; güncel fiyat her zaman fiyat sağlayıcıdan istenir.
/// </summary>
public class Varlik
{
    public int Id { get; private set; }
    public string Sembol { get; private set; } = string.Empty;
    public string Ad { get; private set; } = string.Empty;
    public VarlikTuru Tur { get; private set; }
    public Piyasa Piyasa { get; private set; }

    /// <summary>Varlığın fiyatlandığı para birimi (ABD hissesi USD, BIST ve döviz çiftleri TRY).</summary>
    public ParaBirimi ParaBirimi { get; private set; }

    // EF Core için parametresiz constructor.
    protected Varlik()
    {
    }

    public Varlik(string sembol, string ad, VarlikTuru tur, Piyasa piyasa, ParaBirimi paraBirimi)
    {
        if (string.IsNullOrWhiteSpace(sembol))
            throw new ArgumentException("Sembol boş olamaz.", nameof(sembol));

        Sembol = sembol.Trim().ToUpperInvariant();
        Ad = ad;
        Tur = tur;
        Piyasa = piyasa;
        ParaBirimi = paraBirimi;
    }

    /// <summary>Görünen adı değiştirir. Sembol, tür, piyasa ve para birimi sonradan değişmez.</summary>
    public void AdDegistir(string yeniAd)
    {
        if (string.IsNullOrWhiteSpace(yeniAd))
            throw new ArgumentException("Varlık adı boş olamaz.", nameof(yeniAd));
        Ad = yeniAd.Trim();
    }
}
