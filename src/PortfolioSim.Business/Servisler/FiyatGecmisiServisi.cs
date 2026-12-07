using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Gunluk;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Servisler;

/// <summary>
/// Grafikler için fiyat geçmişini veritabanında tutar. Kurallar burada:
///   1) Dakikalık kayıt sıklığı: bir varlık için en fazla <see cref="KayitAraligi"/>'nda bir kayıt (her tick'te değil),
///      böylece fiyat akışı 3 sn'de bir dönse de veritabanı şişmez.
///   2) Aykırı fiyat koruması: son kayıtlı fiyattan eşikten (varsayılan %10) fazla sapan fiyat kaydedilmez, günlüğe
///      yazılır (bkz. <see cref="AykiriFiyatFiltresi"/>). Son kayıtlı fiyatlar veritabanından okunur; uygulama yeniden
///      açıldıktan sonraki ilk fiyat da denetlenir.
///   3) Gösterim: son <see cref="GosterimSuresi"/>'nin dakikalık kayıtları + son <see cref="GunlukGunSayisi"/> iş gününün
///      günlük kayıtları.
///   4) Saklama: dakikalık kayıtlar <see cref="SaklamaSuresi"/>; günlük kayıtlar pencere (son N iş günü) kadar.
/// Günlük kayıtları GecmisDoldurucu yazar. Zaman her metoda parametre olarak verilir (saate bağımlı değil),
/// bu yüzden testte "1 dakika sonra" kolayca denenir.
/// </summary>
public class FiyatGecmisiServisi
{
    private const string GunlukKaynagi = "Fiyat geçmişi";

    private readonly FiyatGecmisiDeposu _depo;
    private readonly AykiriFiyatFiltresi _filtre;
    private readonly IUygulamaGunlugu? _gunluk;

    /// <summary>VarlikId → bu varlık için son dakikalık kaydın zamanı (UTC). İlk kullanımda veritabanından doldurulur.</summary>
    private Dictionary<int, DateTime>? _sonKayitlar;

    public TimeSpan KayitAraligi { get; }
    public TimeSpan GosterimSuresi { get; }
    public TimeSpan SaklamaSuresi { get; }
    public int GunlukGunSayisi { get; }

    /// <summary>Aykırı fiyat eşiği ve onay sayısı.</summary>
    public AykiriFiyatAyarlari AykiriAyarlar => _filtre.Ayarlar;

    public FiyatGecmisiServisi(FiyatGecmisiDeposu depo,
        TimeSpan? kayitAraligi = null, TimeSpan? gosterimSuresi = null, TimeSpan? saklamaSuresi = null,
        int gunlukGunSayisi = GunlukPencere.VarsayilanGunSayisi,
        AykiriFiyatAyarlari? aykiriAyarlar = null, IUygulamaGunlugu? gunluk = null)
    {
        _depo = depo;
        KayitAraligi = kayitAraligi ?? TimeSpan.FromSeconds(60);
        GosterimSuresi = gosterimSuresi ?? TimeSpan.FromHours(24);
        SaklamaSuresi = saklamaSuresi ?? TimeSpan.FromDays(7);
        GunlukGunSayisi = gunlukGunSayisi;
        _filtre = new AykiriFiyatFiltresi(aykiriAyarlar);
        _gunluk = gunluk;
    }

    /// <summary>
    /// Verilen canlı fiyatlardan, son dakikalık kaydı üzerinden en az <see cref="KayitAraligi"/> geçmiş olanları kaydeder.
    /// Aykırı fiyatlar kaydedilmez (günlüğe yazılır); son geçerli fiyat korunur.
    /// Uygulama yeniden açılsa da kurallar geçerlidir: son kayıt zamanları ve fiyatları veritabanından okunur.
    /// </summary>
    /// <param name="fiyatlar">Varlık, fiyat ve fiyatın geldiği kaynak (örn. "TCMB + simüle gün içi hareket").</param>
    /// <returns>Gerçekten yazılan kayıtlar (grafiğin kalıcı serisine eklenebilsin diye).</returns>
    public IReadOnlyList<FiyatKaydi> KaydetGerekirse(
        IEnumerable<(Varlik Varlik, decimal Fiyat, string Kaynak)> fiyatlar, DateTime simdiUtc)
    {
        if (_sonKayitlar is null)
        {
            _sonKayitlar = _depo.SonDakikalikKayitZamanlari();
            foreach (var (varlikId, _, fiyat) in _depo.SonDakikalikFiyatlar())
                _filtre.SonGecerliAyarla(Anahtar(varlikId), fiyat);
        }

        var yeniler = new List<FiyatKaydi>();
        foreach (var (varlik, fiyat, kaynak) in fiyatlar)
        {
            if (fiyat <= 0)
                continue;   // fiyat alınamadıysa kaydedecek bir şey yok
            if (_sonKayitlar.TryGetValue(varlik.Id, out var son) && simdiUtc - son < KayitAraligi)
                continue;   // bu varlık için yakın zamanda kayıt var

            var karar = _filtre.Degerlendir(Anahtar(varlik.Id), fiyat);
            if (karar.Aciklama is not null)
                _gunluk?.Yaz(GunlukKaynagi, $"{varlik.Sembol} ({kaynak}): {karar.Aciklama}");
            if (!karar.Kabul)
                continue;   // aykırı: kaydedilmez; sonraki turda yeniden değerlendirilir

            yeniler.Add(new FiyatKaydi(varlik, fiyat, simdiUtc, FiyatKaydiTuru.Dakikalik,
                string.IsNullOrWhiteSpace(kaynak) ? FiyatKaynaklari.Canli : kaynak));
        }

        _depo.TopluEkle(yeniler);   // hata olursa sözlük güncellenmez; sonraki turda yeniden denenir

        foreach (var kayit in yeniler)
            _sonKayitlar[kayit.VarlikId] = kayit.Zaman;
        return yeniler;
    }

    /// <summary>
    /// TEK SEFERLİK BAKIM: veritabanında zaten duran bozuk dakikalık kayıtları siler. Her varlığın kayıtları zaman
    /// sırasıyla canlı kayıttaki filtrenin aynısından geçirilir. Reddedilen kayıtlar hem öncesinden hem sonrasından
    /// eşikten fazla kopuksa (fiyat eski seviyeye geri dönmüşse: tek tick'lik çukur/tepe) bozuktur ve silinir. Fiyat yeni seviyede kalıyorsa (art arda
    /// tutarlı fiyatlarla onaylandıysa) kayıtlar gerçek harekettir, dokunulmaz. Sonu belirsiz kalanlar da silinmez.
    /// Gerçek bir sıçramayı silmemek için temkinlidir. Birden çok kez çalıştırılabilir; ikinci çalıştırmada silecek bir şey kalmaz.
    /// </summary>
    /// <returns>Silinen kayıtlar (sembol, zaman, fiyat, kaynak) — raporlamak için.</returns>
    public IReadOnlyList<FiyatKaydi> AykiriKayitlariTemizle()
    {
        var silinecekler = new List<FiyatKaydi>();
        foreach (var grup in _depo.DakikalikKayitlar().GroupBy(k => k.VarlikId))
        {
            var filtre = new AykiriFiyatFiltresi(_filtre.Ayarlar);
            var bekleyen = new List<FiyatKaydi>();   // reddedilen, akıbeti henüz belli olmayan kayıtlar
            foreach (var kayit in grup)
            {
                var karar = filtre.Degerlendir("x", kayit.Fiyat);
                if (!karar.Kabul)
                {
                    bekleyen.Add(kayit);
                    continue;
                }
                // Bozuk sayılması için iki şart: fiyat eski seviyeye döndü (normal kabul) VE dönüş fiyatı, reddedilen son
                // kayıttan da eşikten fazla uzak. Yani kayıt İKİ komşusundan da kopuk bir çukur/tepe. Dönüş fiyatı
                // reddedilene yakınsa (ör. simülasyon önceki oturumda kaymış, yeniden açılışta gerçek kura sabitlenmiş)
                // reddedilenler gerçek harekettir, silinmez.
                if (karar.Aciklama is null && bekleyen.Count > 0
                    && AykiriFiyatFiltresi.Sapma(bekleyen[^1].Fiyat, kayit.Fiyat) > filtre.Ayarlar.EsikOrani)
                    silinecekler.AddRange(bekleyen);
                bekleyen.Clear();
            }
        }

        _depo.IdIleSil(silinecekler.Select(k => k.Id).ToList());
        foreach (var kayit in silinecekler)
            _gunluk?.Yaz(GunlukKaynagi,
                $"Bakım: bozuk kayıt silindi — {kayit.Varlik?.Sembol} {kayit.Zaman:yyyy-MM-dd HH:mm:ss} UTC, {kayit.Fiyat} ({kayit.Kaynak})");

        _sonKayitlar = null;   // son fiyatlar değişmiş olabilir; bir sonraki kayıtta veritabanından yeniden okunur
        return silinecekler;
    }

    /// <summary>Grafikte gösterilecek kayıtlar (dakikalık son 24 saat + günlük son 60 iş günü), eskiden yeniye.</summary>
    public IReadOnlyList<FiyatKaydi> GosterimKayitlari(DateTime simdiUtc) =>
        _depo.GosterimKayitlari(simdiUtc - GosterimSuresi, GunlukBaslangic(simdiUtc));

    /// <summary>Bir varlığın son <paramref name="gunSayisi"/> takvim gününün kayıtları (dakikalık + günlük), eskiden yeniye.</summary>
    public IReadOnlyList<FiyatKaydi> VarlikGecmisi(int varlikId, DateTime simdiUtc, int gunSayisi = 30) =>
        _depo.VarlikKayitlari(varlikId, simdiUtc.AddDays(-gunSayisi));

    /// <summary>Saklama süresini aşan kayıtları siler (dakikalık: 7 gün, günlük: pencere dışı); silinen toplam sayıyı döner.</summary>
    public int EskileriTemizle(DateTime simdiUtc) =>
        _depo.ZamandanOnceSil(FiyatKaydiTuru.Dakikalik, simdiUtc - SaklamaSuresi)
        + _depo.ZamandanOnceSil(FiyatKaydiTuru.Gunluk, GunlukBaslangic(simdiUtc));

    /// <summary>
    /// Fiyat sağlayıcının aykırı fiyat filtresini her varlığın son kayıtlı fiyatıyla besler. Açılışta çağrılır: böylece
    /// uygulama açıldıktan sonraki İLK fiyat da denetlenir (ör. gerçek kaynak hata verip simülasyonun örnek başlangıç
    /// fiyatına düşüldüğünde).
    /// </summary>
    public void FiltreyiBesle(AykiriFiyatFiltresi filtre)
    {
        foreach (var (_, sembol, fiyat) in _depo.SonDakikalikFiyatlar())
            filtre.SonGecerliAyarla(sembol, fiyat);
    }

    private static string Anahtar(int varlikId) => varlikId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private DateTime GunlukBaslangic(DateTime simdiUtc) =>
        GunlukPencere.BaslangicZamani(DateOnly.FromDateTime(simdiUtc), GunlukGunSayisi);
}
