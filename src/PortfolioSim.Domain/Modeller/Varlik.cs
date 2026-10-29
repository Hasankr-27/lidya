using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Domain.Modeller;

/// <summary>Alınıp satılabilen bir varlık (örn. THYAO hissesi).</summary>
public class Varlik
{
    public int Id { get; private set; }
    public string Sembol { get; private set; } = string.Empty;
    public string Ad { get; private set; } = string.Empty;
    public VarlikTuru Tur { get; private set; }
    public decimal GuncelFiyat { get; private set; }

    // EF Core için parametresiz constructor.
    protected Varlik()
    {
    }

    public Varlik(string sembol, string ad, VarlikTuru tur, decimal guncelFiyat)
    {
        if (string.IsNullOrWhiteSpace(sembol))
            throw new ArgumentException("Sembol boş olamaz.", nameof(sembol));
        if (guncelFiyat <= 0)
            throw new ArgumentException("Fiyat sıfırdan büyük olmalı.", nameof(guncelFiyat));

        Sembol = sembol.Trim().ToUpperInvariant();
        Ad = ad;
        Tur = tur;
        GuncelFiyat = guncelFiyat;
    }

    /// <summary>Fiyat sadece bu metodla değişir (kapsülleme); geçersiz fiyat reddedilir.</summary>
    public void FiyatGuncelle(decimal yeniFiyat)
    {
        if (yeniFiyat <= 0)
            throw new ArgumentException("Fiyat sıfırdan büyük olmalı.", nameof(yeniFiyat));
        GuncelFiyat = yeniFiyat;
    }
}
