using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Servisler;

/// <summary>
/// Dış API'lerin planda KAPALI uçlarını hatırlar (HTTP 403, ör. Finnhub ücretsiz planında stock/price-target ve
/// stock/candle). Kapalı bir uca <see cref="YenidenDenemeSuresi"/> boyunca hiç istek atılmaz; süre dolunca bir kez
/// yeniden denenir (plan yükseltilmiş olabilir). Anahtar değişirse kayıt geçersiz sayılır ve uç hemen denenir.
///
/// Kural (soyut sınıfta, bir kez yazılır) ile saklama yeri (alt sınıflarda) ayrıdır:
///   BellekKapaliUcKaydi      → yalnızca uygulama açıkken (testler, anahtar/veritabanı yokken)
///   VeritabaniKapaliUcKaydi  → "KapaliUclar" tablosu; uygulama kapanıp açılsa da hatırlanır
/// </summary>
public abstract class KapaliUcKaydi
{
    /// <summary>Kapalı bir ucun yeniden deneneceği süre. Ücretsiz plan kısıtı kalıcıdır; haftada bir kontrol yeter.</summary>
    public static readonly TimeSpan YenidenDenemeSuresi = TimeSpan.FromDays(7);

    /// <summary>Uç, bu anahtarla, son doğrulamadan bu yana süre dolmadan kapalı mı?</summary>
    public bool KapaliMi(string saglayici, string uc, string anahtar, DateTime simdiUtc) =>
        KayitGetir(saglayici, uc) is { } k
        && k.AnahtarIzi == AnahtarIzi(anahtar)
        && simdiUtc - k.DogrulamaZamani < YenidenDenemeSuresi;

    /// <summary>Sunucu bu uç için "planınızda yok" dedi (403): kaydet.</summary>
    public void KapaliIsaretle(string saglayici, string uc, string anahtar, int httpKodu, DateTime simdiUtc) =>
        KayitYaz(saglayici, uc, AnahtarIzi(anahtar), httpKodu, simdiUtc);

    /// <summary>Uç başarılı yanıt verdi: kapalı kaydı (varsa) silinir.</summary>
    public void AcikIsaretle(string saglayici, string uc)
    {
        if (KayitGetir(saglayici, uc) is not null)
            KayitSil(saglayici, uc);
    }

    /// <summary>
    /// Anahtarın kısa izi: SHA-256 özetinin ilk 12 onaltılık karakteri. Anahtar geri elde edilemez; yalnızca
    /// "aynı anahtar mı?" sorusuna cevap verir.
    /// </summary>
    public static string AnahtarIzi(string anahtar) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(anahtar.Trim())))[..KapaliUc.AnahtarIziUzunlugu].ToLowerInvariant();

    protected abstract KapaliUc? KayitGetir(string saglayici, string uc);

    protected abstract void KayitYaz(string saglayici, string uc, string anahtarIzi, int httpKodu, DateTime zaman);

    protected abstract void KayitSil(string saglayici, string uc);
}

/// <summary>Yalnızca bellekte tutar; uygulama kapanınca unutulur.</summary>
public sealed class BellekKapaliUcKaydi : KapaliUcKaydi
{
    private readonly Dictionary<(string, string), KapaliUc> _kayitlar = new();
    private readonly object _kilit = new();

    protected override KapaliUc? KayitGetir(string saglayici, string uc)
    {
        lock (_kilit)
            return _kayitlar.GetValueOrDefault((saglayici, uc));
    }

    protected override void KayitYaz(string saglayici, string uc, string anahtarIzi, int httpKodu, DateTime zaman)
    {
        lock (_kilit)
            _kayitlar[(saglayici, uc)] = new KapaliUc(saglayici, uc, anahtarIzi, httpKodu, zaman);
    }

    protected override void KayitSil(string saglayici, string uc)
    {
        lock (_kilit)
            _kayitlar.Remove((saglayici, uc));
    }
}

/// <summary>
/// "KapaliUclar" tablosunda tutar; uygulama yeniden açıldığında kapalı uçlar yine bilinir ve istek atılmaz.
/// Her işlem kendi kısa ömürlü bağlamını açar (VeritabaniKurOnbellegi gibi); ana oturumdan bağımsızdır.
/// Veritabanı hatası uygulamayı durdurmaz: okunamazsa uç "açık" sayılır (en kötü ihtimalle bir istek fazla atılır).
/// </summary>
public sealed class VeritabaniKapaliUcKaydi : KapaliUcKaydi
{
    private readonly DbContextOptions<PortfolioSimContext> _ayarlar;
    private readonly object _kilit = new();

    public VeritabaniKapaliUcKaydi(DbContextOptions<PortfolioSimContext> ayarlar)
    {
        _ayarlar = ayarlar;
    }

    /// <summary>Yerel SQLite dosyasındaki kayıt (arayüz Data katmanını bilmeden kullanabilsin diye).</summary>
    public static VeritabaniKapaliUcKaydi DosyaIle(string dosyaYolu = BaglamAyarlari.VarsayilanDosya) =>
        new(BaglamAyarlari.SqliteDosyasi(dosyaYolu));

    protected override KapaliUc? KayitGetir(string saglayici, string uc) =>
        Guvenli(d => d.Getir(saglayici, uc));

    protected override void KayitYaz(string saglayici, string uc, string anahtarIzi, int httpKodu, DateTime zaman) =>
        Guvenli(d => { d.EkleVeyaGuncelle(saglayici, uc, anahtarIzi, httpKodu, zaman); return (KapaliUc?)null; });

    protected override void KayitSil(string saglayici, string uc) =>
        Guvenli(d => { d.Kaldir(saglayici, uc); return (KapaliUc?)null; });

    private KapaliUc? Guvenli(Func<KapaliUcDeposu, KapaliUc?> islem)
    {
        try
        {
            lock (_kilit)
            {
                using var baglam = new PortfolioSimContext(_ayarlar);
                return islem(new KapaliUcDeposu(baglam));
            }
        }
        catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            return null;   // kayıt yazılamadı/okunamadı: uç açık sayılır, uygulama çalışmaya devam eder
        }
    }
}
