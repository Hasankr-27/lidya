using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;

namespace Lidya.Domain.Emirler;

/// <summary>
/// Tüm emir türlerinin ortak atası (soyut sınıf). Ortak alanlar ve durum geçişleri burada;
/// "koşul ne zaman sağlanır?" sorusunu her alt sınıf kendi cevaplar (çok biçimlilik).
/// </summary>
public abstract class Emir
{
    /// <summary>
    /// Tek emirde girilebilecek en büyük adet. Gerçekçi bir simülasyon için fazlasıyla yeterli; asıl amacı
    /// "adet × fiyat" çarpımının decimal sınırını aşıp (OverflowException) motoru bozmasını engellemek.
    /// </summary>
    public const decimal EnBuyukAdet = 1_000_000_000m;

    /// <summary>İptal nedeni metninin veritabanındaki en büyük uzunluğu.</summary>
    public const int IptalNedeniEnUzun = 300;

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

    /// <summary>Emir iptal edildiyse nedeni (örn. "Yetersiz bakiye", "Kullanıcı iptali"); değilse null.</summary>
    public string? IptalNedeni { get; private set; }

    // EF Core için parametresiz constructor.
    protected Emir()
    {
    }

    protected Emir(Hesap hesap, Varlik varlik, EmirYonu yon, decimal adet)
    {
        ArgumentNullException.ThrowIfNull(hesap);
        ArgumentNullException.ThrowIfNull(varlik);
        if (AdetHatasi(varlik, adet) is { } hata)
            throw new GecersizEmirException(hata);

        Hesap = hesap;
        Varlik = varlik;
        Yon = yon;
        Adet = adet;
        OlusturmaZamani = DateTime.UtcNow;
    }

    /// <summary>
    /// Adet kuralları; kural bozuluyorsa nedenini, uygunsa null döner. Hem constructor'da hem açılış onarımında
    /// (veritabanından okunan eski emirler için) kullanılır.
    /// </summary>
    public static string? AdetHatasi(Varlik varlik, decimal adet)
    {
        if (adet <= 0)
            return "Emir adedi sıfırdan büyük olmalı.";
        if (adet > EnBuyukAdet)
            return $"Adet çok büyük; tek emirde en fazla {EnBuyukAdet:N0} girilebilir.";

        // Hisseler (ABD ve BIST) tam adet işlem görür; döviz çiftlerinde kesirli miktar serbesttir (örn. 150,5 USD).
        if (varlik.Tur == VarlikTuru.Hisse && adet != decimal.Truncate(adet))
            return $"{varlik.Sembol} bir hisse; adet tam sayı olmalı (girilen: {adet}).";
        return null;
    }

    /// <summary>
    /// Emir şu an kurallara uyuyor mu? Uymuyorsa nedenini döner. Alt sınıflar kendi kurallarını ekler
    /// (limit/stop fiyatı pozitif olmalı). Veritabanındaki eski, bozuk emirleri bulmak için kullanılır.
    /// </summary>
    public virtual string? KuralIhlali() => AdetHatasi(Varlik, Adet);

    /// <summary>Güncel fiyata (varlığın para biriminde) göre emrin gerçekleşme koşulu sağlandı mı?</summary>
    public abstract bool KosulSaglandiMi(decimal guncelFiyat);

    /// <summary>
    /// Kullanıcının belirlediği fiyat (limit/stop fiyatı); piyasa emrinde null, çünkü güncel fiyattan gerçekleşir.
    /// Tahmini tutar hesaplanırken kullanılır. Yalnızca okunur, veritabanına ayrı kolon olarak yazılmaz.
    /// </summary>
    public virtual decimal? BelirlenenFiyat => null;

    /// <summary>Emri gerçekleşti olarak işaretler. Sadece bekleyen emirde çalışır.</summary>
    public void Gerceklestir()
    {
        BekleyenMiKontrolEt("gerçekleştirilemez");
        Durum = EmirDurumu.Gerceklesti;
    }

    /// <summary>Emri iptal eder ve nedenini saklar. Sadece bekleyen emirde çalışır.</summary>
    public void IptalEt(string? neden = null)
    {
        BekleyenMiKontrolEt("iptal edilemez");
        Durum = EmirDurumu.IptalEdildi;
        if (!string.IsNullOrWhiteSpace(neden))
            IptalNedeni = neden.Length > IptalNedeniEnUzun ? neden[..(IptalNedeniEnUzun - 1)] + "…" : neden.Trim();
    }

    /// <summary>Durumun ekranda okunan adı: "bekliyor", "gerçekleşmiş", "iptal edilmiş".</summary>
    public static string DurumAdi(EmirDurumu durum) => durum switch
    {
        EmirDurumu.Gerceklesti => "gerçekleşmiş",
        EmirDurumu.IptalEdildi => "iptal edilmiş",
        _ => "bekliyor",
    };

    private void BekleyenMiKontrolEt(string islem)
    {
        // Ör. "Emir gerçekleşmiş olduğu için iptal edilemez; yalnızca bekleyen emirde bu işlem yapılabilir."
        if (Durum != EmirDurumu.Bekliyor)
            throw new GecersizEmirException(
                $"Emir {DurumAdi(Durum)} olduğu için {islem}; yalnızca bekleyen emirde bu işlem yapılabilir.");
    }
}
