using Microsoft.EntityFrameworkCore;
using PortfolioSim.Business.Motor;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;

namespace PortfolioSim.Business.Servisler;

/// <summary>
/// Uygulamanın açılış noktası: veritabanı bağlantısını açar, VeriTabaniBaslatici'yı çalıştırır
/// (migration + katalog) ve tüm servisleri aynı bağlam üzerinde kurar.
/// Arayüz (ConsoleDemo, ileride DevExpress formu) sadece bu sınıfı ve servisleri kullanır.
/// "using" ile açılıp kapatılır; kapatınca bağlantı serbest kalır.
/// </summary>
public sealed class PortfoySimOturumu : IDisposable
{
    private readonly PortfolioSimContext _baglam;

    public HesapServisi Hesaplar { get; }
    public VarlikServisi Varliklar { get; }
    public EmirServisi Emirler { get; }
    public IslemServisi Islemler { get; }
    public FiyatGecmisiServisi FiyatGecmisi { get; }

    /// <param name="gunluk">Fiyat geçmişindeki aykırı fiyat ve bakım olaylarının yazılacağı günlük (yoksa yazılmaz).</param>
    /// <param name="aykiriAyarlar">Aykırı fiyat eşiği; verilmezse %10.</param>
    public PortfoySimOturumu(DbContextOptions<PortfolioSimContext> ayarlar, EmirMotoru motor,
        Gunluk.IUygulamaGunlugu? gunluk = null, Fiyat.AykiriFiyatAyarlari? aykiriAyarlar = null)
    {
        _baglam = new PortfolioSimContext(ayarlar);
        try
        {
            VeriTabaniBaslatici.Hazirla(_baglam);
        }
        catch
        {
            // Dosya bozuksa (veya açılamazsa) bağlam bırakılır; aksi halde dosya açık kalır ve kenara alınamaz.
            _baglam.Dispose();
            throw;
        }

        var kayitBirimi = new KayitBirimi(_baglam);
        var emirDeposu = new EmirDeposu(_baglam);
        var islemDeposu = new IslemDeposu(_baglam);
        Hesaplar = new HesapServisi(new HesapDeposu(_baglam), emirDeposu, islemDeposu, kayitBirimi);
        Varliklar = new VarlikServisi(new VarlikDeposu(_baglam), kayitBirimi);
        Emirler = new EmirServisi(emirDeposu, islemDeposu, kayitBirimi, motor, gunluk);
        Islemler = new IslemServisi(islemDeposu, kayitBirimi);
        FiyatGecmisi = new FiyatGecmisiServisi(new FiyatGecmisiDeposu(_baglam), aykiriAyarlar: aykiriAyarlar, gunluk: gunluk);
    }

    /// <summary>Yerel SQLite dosyasıyla oturum açar (varsayılan: portfoysim.db).</summary>
    public static PortfoySimOturumu DosyaIleAc(EmirMotoru motor, string dosyaYolu = BaglamAyarlari.VarsayilanDosya,
        Gunluk.IUygulamaGunlugu? gunluk = null, Fiyat.AykiriFiyatAyarlari? aykiriAyarlar = null) =>
        new(BaglamAyarlari.SqliteDosyasi(dosyaYolu), motor, gunluk, aykiriAyarlar);

    public void Dispose() => _baglam.Dispose();
}
