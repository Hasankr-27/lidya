namespace PortfolioSim.Domain.Modeller;

/// <summary>
/// Bir varlığın belli bir andaki fiyatı (fiyat geçmişi). Grafikler uygulama kapanıp açılınca da geçmişi
/// gösterebilsin diye saklanır. Her fiyat değişimi değil, varlık başına dakikada bir kayıt tutulur
/// (kuralı Business katmanındaki FiyatGecmisiServisi uygular).
/// </summary>
public class FiyatKaydi
{
    public long Id { get; private set; }
    public int VarlikId { get; private set; }
    public Varlik Varlik { get; private set; } = null!;

    /// <summary>Fiyat, VARLIĞIN kendi para biriminde (örn. AAPL için USD).</summary>
    public decimal Fiyat { get; private set; }

    /// <summary>Fiyatın alındığı an, UTC. Ekranda göstermek için ToLocalTime() kullanılır.</summary>
    public DateTime Zaman { get; private set; }

    // EF Core için parametresiz constructor.
    protected FiyatKaydi()
    {
    }

    public FiyatKaydi(Varlik varlik, decimal fiyat, DateTime zamanUtc)
    {
        if (fiyat <= 0)
            throw new ArgumentException("Fiyat sıfırdan büyük olmalı.", nameof(fiyat));
        if (zamanUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Zaman UTC olmalı.", nameof(zamanUtc));

        Varlik = varlik;
        VarlikId = varlik.Id;
        Fiyat = fiyat;
        Zaman = zamanUtc;
    }
}
