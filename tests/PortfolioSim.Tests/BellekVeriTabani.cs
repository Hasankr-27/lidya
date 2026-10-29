using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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

    public void Dispose() => _baglanti.Dispose();
}

/// <summary>Bir DbContext üzerinde tüm servisleri kurar.</summary>
public class TestServisleri
{
    public HesapServisi Hesaplar { get; }
    public VarlikServisi Varliklar { get; }
    public EmirServisi Emirler { get; }
    public IslemServisi Islemler { get; }

    public TestServisleri(PortfolioSimContext baglam)
    {
        var kayitBirimi = new KayitBirimi(baglam);
        var emirDeposu = new EmirDeposu(baglam);
        Hesaplar = new HesapServisi(new HesapDeposu(baglam), emirDeposu, kayitBirimi);
        Varliklar = new VarlikServisi(new VeriDeposu<Domain.Modeller.Varlik>(baglam), kayitBirimi);
        Emirler = new EmirServisi(emirDeposu, kayitBirimi);
        Islemler = new IslemServisi(new IslemDeposu(baglam), kayitBirimi);
    }
}
