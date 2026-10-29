using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Domain.Emirler;

/// <summary>
/// Tüm emir türlerinin ortak atası (soyut sınıf). Ortak alanlar ve durum geçişleri burada;
/// "koşul ne zaman sağlanır?" sorusunu her alt sınıf kendi cevaplar (çok biçimlilik).
/// </summary>
public abstract class Emir
{
    public int Id { get; private set; }
    public int HesapId { get; private set; }
    public Hesap Hesap { get; private set; } = null!;
    public int VarlikId { get; private set; }
    public Varlik Varlik { get; private set; } = null!;
    public EmirYonu Yon { get; private set; }
    public decimal Adet { get; private set; }
    public EmirDurumu Durum { get; private set; } = EmirDurumu.Bekliyor;
    /// <summary>Oluşturma zamanı, UTC. Ekranda göstermek için ToLocalTime() kullanılır.</summary>
    public DateTime OlusturmaZamani { get; private set; }

    // EF Core için parametresiz constructor.
    protected Emir()
    {
    }

    protected Emir(Hesap hesap, Varlik varlik, EmirYonu yon, decimal adet)
    {
        ArgumentNullException.ThrowIfNull(hesap);
        ArgumentNullException.ThrowIfNull(varlik);
        if (adet <= 0)
            throw new GecersizEmirException("Emir adedi sıfırdan büyük olmalı.");

        // Hisseler (ABD ve BIST) tam adet işlem görür; döviz çiftlerinde kesirli miktar serbesttir (örn. 150,5 USD).
        if (varlik.Tur == VarlikTuru.Hisse && adet != decimal.Truncate(adet))
            throw new GecersizEmirException($"{varlik.Sembol} bir hisse; adet tam sayı olmalı (girilen: {adet}).");

        Hesap = hesap;
        Varlik = varlik;
        Yon = yon;
        Adet = adet;
        OlusturmaZamani = DateTime.UtcNow;
    }

    /// <summary>Güncel fiyata (varlığın para biriminde) göre emrin gerçekleşme koşulu sağlandı mı?</summary>
    public abstract bool KosulSaglandiMi(decimal guncelFiyat);

    /// <summary>Emri gerçekleşti olarak işaretler. Sadece bekleyen emirde çalışır.</summary>
    public void Gerceklestir()
    {
        BekleyenMiKontrolEt("gerçekleştirilemez");
        Durum = EmirDurumu.Gerceklesti;
    }

    /// <summary>Emri iptal eder. Sadece bekleyen emirde çalışır.</summary>
    public void IptalEt()
    {
        BekleyenMiKontrolEt("iptal edilemez");
        Durum = EmirDurumu.IptalEdildi;
    }

    private void BekleyenMiKontrolEt(string islem)
    {
        if (Durum != EmirDurumu.Bekliyor)
            throw new GecersizEmirException($"Emir {Durum} durumunda olduğu için {islem}.");
    }
}
