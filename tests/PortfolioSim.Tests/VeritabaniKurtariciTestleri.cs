using PortfolioSim.Business.Motor;
using PortfolioSim.Business.Servisler;

namespace PortfolioSim.Tests;

/// <summary>Bozuk veritabanı dosyası: anlaşılır Türkçe mesaj ve "kenara alıp yeniden başla" akışı.</summary>
public sealed class VeritabaniKurtariciTestleri : IDisposable
{
    private readonly string _klasor = Path.Combine(Path.GetTempPath(), "portfoysim-test-" + Guid.NewGuid().ToString("N"));
    private string DosyaYolu => Path.Combine(_klasor, "portfoysim.db");

    public VeritabaniKurtariciTestleri() => Directory.CreateDirectory(_klasor);

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_klasor, recursive: true); } catch (IOException) { /* geçici klasör; silinemezse önemsiz */ }
    }

    private static EmirMotoru Motor() => new(new SahteFiyatSaglayici(), Ornek.Kur());

    private Exception BozukDosyayiAcmayaCalis()
    {
        File.WriteAllText(DosyaYolu, "bu bir veritabanı değil, bozuk dosya");
        return Assert.ThrowsAny<Exception>(() => PortfoySimOturumu.DosyaIleAc(Motor(), DosyaYolu));
    }

    [Fact]
    public void BozukDosya_BozukOlarakTaninir_MesajTurkceVeYolGosterir()
    {
        var hata = BozukDosyayiAcmayaCalis();

        Assert.True(VeritabaniKurtarici.VeritabaniHatasiMi(hata));
        Assert.True(VeritabaniKurtarici.BozukMu(hata));

        string mesaj = VeritabaniKurtarici.KullaniciMesaji(hata, DosyaYolu);
        Assert.StartsWith("Veritabanı dosyası bozuk", mesaj);
        Assert.Contains(DosyaYolu, mesaj);
        Assert.Contains("yeniden adlandırıp", mesaj);
        Assert.Contains("Teknik ayrıntı:", mesaj);   // ham SQLite mesajı yalnızca en sonda
    }

    [Fact]
    public void KenaraAl_EskiDosyayiSilmeden_YeniVeritabaniylaAcilir()
    {
        BozukDosyayiAcmayaCalis();

        string yedek = VeritabaniKurtarici.KenaraAl(DosyaYolu, new DateTime(2026, 12, 11, 20, 30, 0));

        Assert.Equal(Path.Combine(_klasor, "portfoysim.bozuk-20261211-203000.db"), yedek);
        Assert.Equal("bu bir veritabanı değil, bozuk dosya", File.ReadAllText(yedek));   // eski içerik korunur
        Assert.False(File.Exists(DosyaYolu));

        using var oturum = PortfoySimOturumu.DosyaIleAc(Motor(), DosyaYolu);   // artık sorunsuz açılır
        Assert.Equal(15, oturum.Varliklar.Listele().Count);
    }

    [Fact]
    public void VeritabaniDisiHata_BozukSayilmaz()
    {
        var hata = new InvalidOperationException("başka bir şey");
        Assert.False(VeritabaniKurtarici.VeritabaniHatasiMi(hata));
        Assert.False(VeritabaniKurtarici.BozukMu(hata));
    }
}
