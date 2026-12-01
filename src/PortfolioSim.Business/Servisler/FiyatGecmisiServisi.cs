using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Servisler;

/// <summary>
/// Grafikler için fiyat geçmişini veritabanında tutar. Üç kural burada:
///   1) Kayıt sıklığı: bir varlık için en fazla <see cref="KayitAraligi"/>'nda bir kayıt (her tick'te değil),
///      böylece fiyat akışı 3 sn'de bir dönse de veritabanı şişmez.
///   2) Gösterim: açılışta son <see cref="GosterimSuresi"/>'nin kayıtları okunur.
///   3) Saklama: <see cref="SaklamaSuresi"/>'nden eski kayıtlar silinir.
/// Zaman her metoda parametre olarak verilir (saat'e bağımlı değil), bu yüzden testte "1 dakika sonra" kolayca denenir.
/// </summary>
public class FiyatGecmisiServisi
{
    private readonly FiyatGecmisiDeposu _depo;

    /// <summary>VarlikId → bu varlık için son kaydın zamanı (UTC). İlk kullanımda veritabanından doldurulur.</summary>
    private Dictionary<int, DateTime>? _sonKayitlar;

    public TimeSpan KayitAraligi { get; }
    public TimeSpan GosterimSuresi { get; }
    public TimeSpan SaklamaSuresi { get; }

    public FiyatGecmisiServisi(FiyatGecmisiDeposu depo,
        TimeSpan? kayitAraligi = null, TimeSpan? gosterimSuresi = null, TimeSpan? saklamaSuresi = null)
    {
        _depo = depo;
        KayitAraligi = kayitAraligi ?? TimeSpan.FromSeconds(60);
        GosterimSuresi = gosterimSuresi ?? TimeSpan.FromHours(24);
        SaklamaSuresi = saklamaSuresi ?? TimeSpan.FromDays(7);
    }

    /// <summary>
    /// Verilen fiyatlardan, son kaydı üzerinden en az <see cref="KayitAraligi"/> geçmiş olanları kaydeder.
    /// Uygulama yeniden açılsa da kural geçerlidir: son kayıt zamanları veritabanından okunur.
    /// </summary>
    /// <returns>Gerçekten yazılan kayıtlar (grafiğin kalıcı serisine eklenebilsin diye).</returns>
    public IReadOnlyList<FiyatKaydi> KaydetGerekirse(IEnumerable<(Varlik Varlik, decimal Fiyat)> fiyatlar, DateTime simdiUtc)
    {
        _sonKayitlar ??= _depo.SonKayitZamanlari();

        var yeniler = new List<FiyatKaydi>();
        foreach (var (varlik, fiyat) in fiyatlar)
        {
            if (fiyat <= 0)
                continue;   // fiyat alınamadıysa kaydedecek bir şey yok
            if (_sonKayitlar.TryGetValue(varlik.Id, out var son) && simdiUtc - son < KayitAraligi)
                continue;   // bu varlık için yakın zamanda kayıt var

            yeniler.Add(new FiyatKaydi(varlik, fiyat, simdiUtc));
        }

        _depo.TopluEkle(yeniler);   // hata olursa sözlük güncellenmez; sonraki turda yeniden denenir

        foreach (var kayit in yeniler)
            _sonKayitlar[kayit.VarlikId] = kayit.Zaman;
        return yeniler;
    }

    /// <summary>Son <see cref="GosterimSuresi"/> içindeki tüm kayıtlar, eskiden yeniye (açılışta grafiği doldurmak için).</summary>
    public IReadOnlyList<FiyatKaydi> GosterimKayitlari(DateTime simdiUtc) => _depo.ZamandanSonra(simdiUtc - GosterimSuresi);

    /// <summary><see cref="SaklamaSuresi"/>'nden eski kayıtları siler; silinen kayıt sayısını döner.</summary>
    public int EskileriTemizle(DateTime simdiUtc) => _depo.ZamandanOnceSil(simdiUtc - SaklamaSuresi);
}
