using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Servisler;

/// <summary>
/// Grafikler için fiyat geçmişini veritabanında tutar. Kurallar burada:
///   1) Dakikalık kayıt sıklığı: bir varlık için en fazla <see cref="KayitAraligi"/>'nda bir kayıt (her tick'te değil),
///      böylece fiyat akışı 3 sn'de bir dönse de veritabanı şişmez.
///   2) Gösterim: son <see cref="GosterimSuresi"/>'nin dakikalık kayıtları + son <see cref="GunlukGunSayisi"/> iş gününün
///      günlük kayıtları.
///   3) Saklama: dakikalık kayıtlar <see cref="SaklamaSuresi"/>; günlük kayıtlar pencere (son N iş günü) kadar.
/// Günlük kayıtları GecmisDoldurucu yazar. Zaman her metoda parametre olarak verilir (saate bağımlı değil),
/// bu yüzden testte "1 dakika sonra" kolayca denenir.
/// </summary>
public class FiyatGecmisiServisi
{
    private readonly FiyatGecmisiDeposu _depo;

    /// <summary>VarlikId → bu varlık için son dakikalık kaydın zamanı (UTC). İlk kullanımda veritabanından doldurulur.</summary>
    private Dictionary<int, DateTime>? _sonKayitlar;

    public TimeSpan KayitAraligi { get; }
    public TimeSpan GosterimSuresi { get; }
    public TimeSpan SaklamaSuresi { get; }
    public int GunlukGunSayisi { get; }

    public FiyatGecmisiServisi(FiyatGecmisiDeposu depo,
        TimeSpan? kayitAraligi = null, TimeSpan? gosterimSuresi = null, TimeSpan? saklamaSuresi = null,
        int gunlukGunSayisi = GunlukPencere.VarsayilanGunSayisi)
    {
        _depo = depo;
        KayitAraligi = kayitAraligi ?? TimeSpan.FromSeconds(60);
        GosterimSuresi = gosterimSuresi ?? TimeSpan.FromHours(24);
        SaklamaSuresi = saklamaSuresi ?? TimeSpan.FromDays(7);
        GunlukGunSayisi = gunlukGunSayisi;
    }

    /// <summary>
    /// Verilen canlı fiyatlardan, son dakikalık kaydı üzerinden en az <see cref="KayitAraligi"/> geçmiş olanları kaydeder.
    /// Uygulama yeniden açılsa da kural geçerlidir: son kayıt zamanları veritabanından okunur.
    /// </summary>
    /// <param name="fiyatlar">Varlık, fiyat ve fiyatın geldiği kaynak (örn. "TCMB + simüle gün içi hareket").</param>
    /// <returns>Gerçekten yazılan kayıtlar (grafiğin kalıcı serisine eklenebilsin diye).</returns>
    public IReadOnlyList<FiyatKaydi> KaydetGerekirse(
        IEnumerable<(Varlik Varlik, decimal Fiyat, string Kaynak)> fiyatlar, DateTime simdiUtc)
    {
        _sonKayitlar ??= _depo.SonDakikalikKayitZamanlari();

        var yeniler = new List<FiyatKaydi>();
        foreach (var (varlik, fiyat, kaynak) in fiyatlar)
        {
            if (fiyat <= 0)
                continue;   // fiyat alınamadıysa kaydedecek bir şey yok
            if (_sonKayitlar.TryGetValue(varlik.Id, out var son) && simdiUtc - son < KayitAraligi)
                continue;   // bu varlık için yakın zamanda kayıt var

            yeniler.Add(new FiyatKaydi(varlik, fiyat, simdiUtc, FiyatKaydiTuru.Dakikalik,
                string.IsNullOrWhiteSpace(kaynak) ? FiyatKaynaklari.Canli : kaynak));
        }

        _depo.TopluEkle(yeniler);   // hata olursa sözlük güncellenmez; sonraki turda yeniden denenir

        foreach (var kayit in yeniler)
            _sonKayitlar[kayit.VarlikId] = kayit.Zaman;
        return yeniler;
    }

    /// <summary>Grafikte gösterilecek kayıtlar (dakikalık son 24 saat + günlük son 30 iş günü), eskiden yeniye.</summary>
    public IReadOnlyList<FiyatKaydi> GosterimKayitlari(DateTime simdiUtc) =>
        _depo.GosterimKayitlari(simdiUtc - GosterimSuresi, GunlukBaslangic(simdiUtc));

    /// <summary>Bir varlığın son <paramref name="gunSayisi"/> takvim gününün kayıtları (dakikalık + günlük), eskiden yeniye.</summary>
    public IReadOnlyList<FiyatKaydi> VarlikGecmisi(int varlikId, DateTime simdiUtc, int gunSayisi = 30) =>
        _depo.VarlikKayitlari(varlikId, simdiUtc.AddDays(-gunSayisi));

    /// <summary>Saklama süresini aşan kayıtları siler (dakikalık: 7 gün, günlük: pencere dışı); silinen toplam sayıyı döner.</summary>
    public int EskileriTemizle(DateTime simdiUtc) =>
        _depo.ZamandanOnceSil(FiyatKaydiTuru.Dakikalik, simdiUtc - SaklamaSuresi)
        + _depo.ZamandanOnceSil(FiyatKaydiTuru.Gunluk, GunlukBaslangic(simdiUtc));

    private DateTime GunlukBaslangic(DateTime simdiUtc) =>
        GunlukPencere.BaslangicZamani(DateOnly.FromDateTime(simdiUtc), GunlukGunSayisi);
}
