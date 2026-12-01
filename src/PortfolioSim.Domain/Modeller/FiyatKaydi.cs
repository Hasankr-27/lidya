using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Domain.Modeller;

/// <summary>
/// Bir varlığın belli bir andaki fiyatı (fiyat geçmişi). Grafikler uygulama kapanıp açılınca da geçmişi
/// gösterebilsin diye saklanır. İki tür vardır (bkz. <see cref="FiyatKaydiTuru"/>):
///   - Dakikalık: uygulama açıkken canlı fiyattan, varlık başına dakikada bir.
///   - Günlük: geçmiş doldurmadan gelen gün sonu/referans fiyatı (TCMB, Finnhub veya simüle geçmiş).
/// Her kaydın nereden geldiği <see cref="Kaynak"/>'ta tutulur ve grafikte gösterilir.
/// </summary>
public class FiyatKaydi
{
    public const int KaynakEnUzun = 60;

    public long Id { get; private set; }
    public int VarlikId { get; private set; }
    public Varlik Varlik { get; private set; } = null!;

    /// <summary>Fiyat, VARLIĞIN kendi para biriminde (örn. AAPL için USD).</summary>
    public decimal Fiyat { get; private set; }

    /// <summary>Fiyatın ait olduğu an, UTC. Günlük kayıtlarda o günün sabit bir saatidir (bkz. FiyatKaynaklari.GunlukZaman).</summary>
    public DateTime Zaman { get; private set; }

    public FiyatKaydiTuru Tur { get; private set; }

    /// <summary>Fiyatın geldiği yer: "TCMB", "Finnhub", "Simüle geçmiş" veya canlı kaynağın adı.</summary>
    public string Kaynak { get; private set; } = string.Empty;

    // EF Core için parametresiz constructor.
    protected FiyatKaydi()
    {
    }

    public FiyatKaydi(Varlik varlik, decimal fiyat, DateTime zamanUtc, FiyatKaydiTuru tur, string kaynak)
    {
        if (fiyat <= 0)
            throw new ArgumentException("Fiyat sıfırdan büyük olmalı.", nameof(fiyat));
        if (zamanUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Zaman UTC olmalı.", nameof(zamanUtc));
        if (string.IsNullOrWhiteSpace(kaynak))
            throw new ArgumentException("Fiyatın kaynağı belirtilmeli.", nameof(kaynak));

        Varlik = varlik;
        VarlikId = varlik.Id;
        Fiyat = fiyat;
        Zaman = zamanUtc;
        Tur = tur;
        Kaynak = kaynak.Length > KaynakEnUzun ? kaynak[..KaynakEnUzun] : kaynak;
    }
}

/// <summary>Fiyat geçmişi kaynak adları ve günlük kayıtların ortak saati.</summary>
public static class FiyatKaynaklari
{
    public const string Tcmb = "TCMB";
    public const string Finnhub = "Finnhub";
    public const string SimuleGecmis = "Simüle geçmiş";

    /// <summary>Kaynağı bilinmeyen (bu alan eklenmeden önce yazılmış) dakikalık kayıtlar.</summary>
    public const string Canli = "Canlı";

    /// <summary>
    /// Günlük kayıtlar o günün 12:30 UTC'sine (15:30 TSİ, TCMB kurlarının yayın saati) yazılır. Kaynak ne olursa olsun
    /// aynı saat kullanıldığı için "bu varlığın bu günü kayıtlı mı?" sorusu tek bir zamana bakılarak cevaplanır.
    /// </summary>
    public static DateTime GunlukZaman(DateOnly gun) => gun.ToDateTime(new TimeOnly(12, 30), DateTimeKind.Utc);
}
