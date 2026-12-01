using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Motor;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;

namespace PortfolioSim.Tests;

/// <summary>
/// Testler için bellekte yaşayan SQLite veritabanı. Gerçek portfoysim.db dosyasına dokunmaz.
/// Bağlantı açık kaldıkça veri durur; böylece "uygulamayı kapatıp açma" yeni DbContext ile taklit edilir.
/// </summary>
public sealed class BellekVeriTabani : IDisposable
{
    private readonly SqliteConnection _baglanti;

    public DbContextOptions<PortfolioSimContext> Ayarlar { get; }

    /// <param name="semaOlustur">true: tabloları EnsureCreated ile kurar. false: boş bırakır (migration testleri için).</param>
    public BellekVeriTabani(bool semaOlustur = true)
    {
        _baglanti = new SqliteConnection("DataSource=:memory:");
        _baglanti.Open();
        Ayarlar = new DbContextOptionsBuilder<PortfolioSimContext>().UseSqlite(_baglanti).Options;

        if (semaOlustur)
        {
            using var baglam = YeniBaglam();
            baglam.Database.EnsureCreated();
        }
    }

    public PortfolioSimContext YeniBaglam() => new(Ayarlar);

    /// <summary>Aynı veritabanına, araya yakalayıcı (interceptor) eklenmiş bir bağlam; hata senaryoları için.</summary>
    public PortfolioSimContext YakalayiciliBaglam(params IInterceptor[] yakalayicilar) =>
        new(new DbContextOptionsBuilder<PortfolioSimContext>().UseSqlite(_baglanti).AddInterceptors(yakalayicilar).Options);

    public void Dispose() => _baglanti.Dispose();
}

/// <summary>Bir DbContext üzerinde tüm servisleri kurar.</summary>
public class TestServisleri
{
    public HesapServisi Hesaplar { get; }
    public VarlikServisi Varliklar { get; }
    public EmirServisi Emirler { get; }
    public IslemServisi Islemler { get; }

    /// <param name="motor">Verilmezse simüle fiyat ve 1 USD = 40 TL sabit kurla bir motor kurulur.</param>
    public TestServisleri(PortfolioSimContext baglam, EmirMotoru? motor = null)
    {
        var kayitBirimi = new KayitBirimi(baglam);
        var emirDeposu = new EmirDeposu(baglam);
        Hesaplar = new HesapServisi(new HesapDeposu(baglam), emirDeposu, new IslemDeposu(baglam), kayitBirimi);
        Varliklar = new VarlikServisi(new VarlikDeposu(baglam), kayitBirimi);
        Emirler = new EmirServisi(emirDeposu, new IslemDeposu(baglam), kayitBirimi,
            motor ?? new EmirMotoru(new SimuleFiyatSaglayici(seed: 1), Ornek.Kur()));
        Islemler = new IslemServisi(new IslemDeposu(baglam), kayitBirimi);
    }
}

/// <summary>Her SaveChanges'te yazma hatası verir; transaction'ın geri alındığını test etmek için.</summary>
public class HataVerenKayitYakalayici : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result) =>
        throw new DbUpdateException("Test: yazma sırasında hata (disk dolu gibi)");
}
