using Microsoft.EntityFrameworkCore;
using Lidya.Data.Baglam;
using Lidya.Data.Depolar;
using Lidya.Domain.Modeller;

namespace Lidya.Business.Kur;

/// <summary>
/// Günlük kurları veritabanındaki "Kurlar" tablosunda saklar; uygulama gün içinde kapatılıp açılsa da
/// API'ye tekrar gidilmez. Her işlem için kısa ömürlü kendi bağlamını açar, böylece uygulamanın
/// ana oturumundan bağımsız çalışır.
/// </summary>
public class VeritabaniKurOnbellegi : IKurOnbellegi
{
    private readonly DbContextOptions<LidyaContext> _ayarlar;

    public VeritabaniKurOnbellegi(DbContextOptions<LidyaContext> ayarlar)
    {
        _ayarlar = ayarlar;
    }

    /// <summary>Yerel SQLite dosyasındaki önbellek (varsayılan: portfoysim.db). Arayüz Data katmanını bilmeden kullanabilsin diye.</summary>
    public static VeritabaniKurOnbellegi DosyaIle(string dosyaYolu = BaglamAyarlari.VarsayilanDosya) =>
        new(BaglamAyarlari.SqliteDosyasi(dosyaYolu));

    public IReadOnlyList<KurKaydi> KurlariGetir()
    {
        using var baglam = new LidyaContext(_ayarlar);
        return new KurDeposu(baglam).Listele();
    }

    public void Kaydet(IReadOnlyList<KurKaydi> kurlar)
    {
        using var baglam = new LidyaContext(_ayarlar);
        new KurDeposu(baglam).EkleVeyaGuncelle(kurlar);
    }
}
