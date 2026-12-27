using System.Globalization;
using Lidya.Business.Portfoy;
using Lidya.Data.Baglam;
using Lidya.Data.Depolar;
using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;

namespace Lidya.Business.Servisler;

/// <summary>
/// Hesaplar (arayüzde "simülasyon") için CRUD, para işlemleri ve simülasyonlar arası geçiş.
/// Arayüz veritabanına değil bu servise konuşur.
/// </summary>
public class HesapServisi
{
    /// <summary>Yeni simülasyonlara önerilen adın başı: "Simülasyon 1", "Simülasyon 2"...</summary>
    public const string VarsayilanAdOnEki = "Simülasyon";

    /// <summary>
    /// Simülasyon adının en fazla uzunluğu (kırpıldıktan sonra). Veritabanı sütunu 100 karakter alır
    /// (LidyaContext: HasMaxLength(100)); kural daha sıkı olduğu için şema değişmeden uygulanır.
    /// </summary>
    public const int AdEnUzun = 40;

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private readonly HesapDeposu _hesaplar;
    private readonly EmirDeposu _emirler;
    private readonly IslemDeposu _islemler;
    private readonly KayitBirimi _kayitBirimi;

    public HesapServisi(HesapDeposu hesaplar, EmirDeposu emirler, IslemDeposu islemler, KayitBirimi kayitBirimi)
    {
        _hesaplar = hesaplar;
        _emirler = emirler;
        _islemler = islemler;
        _kayitBirimi = kayitBirimi;
    }

    // ---- Oluştur (Create) ----

    /// <summary>Yeni hesap açar. Ad kuralları için <see cref="AdHatasi"/>; ad kırpılarak kaydedilir.</summary>
    public Hesap Olustur(string ad, ParaBirimi paraBirimi = ParaBirimi.TRY)
    {
        string temizAd = AdiDogrula(ad, haricHesapId: null);
        var hesap = new Hesap(temizAd, paraBirimi);
        _kayitBirimi.TekSeferdeKaydet(() => _hesaplar.Ekle(hesap));
        return hesap;
    }

    /// <summary>Kullanılmayan ilk "Simülasyon N" adı (silinen simülasyonların numaraları çakışmasın diye).</summary>
    public string YeniAdOner()
    {
        var adlar = _hesaplar.Listele().Select(h => h.Ad).ToList();
        for (int sira = adlar.Count + 1; ; sira++)
        {
            string aday = $"{VarsayilanAdOnEki} {sira}";
            if (!adlar.Any(a => AyniAdMi(a, aday)))
                return aday;
        }
    }

    // ---- Oku (Read) ----

    public IReadOnlyList<Hesap> Listele() => _hesaplar.PozisyonlarlaListele();

    /// <summary>Kayıtlı simülasyonların adları (yeni simülasyon penceresi aynı adı önceden uyarabilsin diye).</summary>
    public IReadOnlyList<string> AdlariListele() => _hesaplar.Listele().Select(h => h.Ad).ToList();

    public Hesap Getir(int hesapId) =>
        _hesaplar.PozisyonlarlaGetir(hesapId) ?? throw new KayitBulunamadiException("Hesap", hesapId);

    /// <summary>En son açılan hesap; hiç açılmamışsa en son oluşturulan. Hiç hesap yoksa null.</summary>
    public Hesap? SonKullanilaniGetir() =>
        Listele()
            .OrderByDescending(h => h.SonKullanimZamani ?? DateTime.MinValue)
            .ThenByDescending(h => h.Id)
            .FirstOrDefault();

    /// <summary>
    /// Simülasyonlar listesi için her hesabın özeti: nakit, toplam portföy değeri (nakit + pozisyonların güncel değeri)
    /// ve işlem sayısı. Bir pozisyonun fiyatı alınamazsa o hesabın portföy değeri null olur, liste yine gelir.
    /// </summary>
    public async Task<IReadOnlyList<SimulasyonOzeti>> OzetleriListeleAsync(PortfoyHesaplayici hesaplayici)
    {
        var islemSayilari = _islemler.HesapBasinaIslemSayilari();
        var ozetler = new List<SimulasyonOzeti>();

        foreach (var hesap in Listele())
        {
            decimal? portfoyDegeri;
            try
            {
                portfoyDegeri = (await hesaplayici.HesaplaAsync(hesap)).ToplamDeger;
            }
            catch (LidyaException)
            {
                portfoyDegeri = null;   // fiyat veya kur yok: liste bu yüzden boş kalmasın
            }

            ozetler.Add(new SimulasyonOzeti(
                hesap.Id, hesap.Ad, hesap.OlusturmaZamani, hesap.ParaBirimi, hesap.Bakiye, portfoyDegeri,
                islemSayilari.GetValueOrDefault(hesap.Id)));
        }
        return ozetler;
    }

    // ---- Güncelle (Update) ----

    /// <summary>Simülasyonu açar (ona geçer): en son kullanılan olarak işaretler ve hesabı döndürür.</summary>
    public Hesap Ac(int hesapId, DateTime? zamanUtc = null)
    {
        var hesap = Getir(hesapId);
        _kayitBirimi.TekSeferdeKaydet(() => hesap.KullanildiOlarakIsaretle(zamanUtc ?? DateTime.UtcNow));
        return hesap;
    }

    /// <summary>Yeniden adlandırma: yeni simülasyondaki ad kurallarının aynısı (<see cref="AdHatasi"/>).</summary>
    public void AdDegistir(int hesapId, string yeniAd)
    {
        var hesap = Getir(hesapId);
        string temizAd = AdiDogrula(yeniAd, haricHesapId: hesapId);
        _kayitBirimi.TekSeferdeKaydet(() =>
        {
            hesap.AdDegistir(temizAd);
            _hesaplar.Guncelle(hesap);
        });
    }

    public void ParaYatir(int hesapId, decimal tutar)
    {
        var hesap = Getir(hesapId);
        _kayitBirimi.TekSeferdeKaydet(() => hesap.ParaYatir(tutar));
    }

    /// <summary>Bakiye yetmezse YetersizBakiyeException fırlar ve hiçbir şey kaydedilmez.</summary>
    public void ParaCek(int hesapId, decimal tutar)
    {
        var hesap = Getir(hesapId);
        _kayitBirimi.TekSeferdeKaydet(() => hesap.ParaCek(tutar));
    }

    // ---- Sil (Delete) ----

    /// <summary>
    /// Simülasyonu tüm emirleri, işlemleri ve pozisyonlarıyla birlikte TEK işlemde siler (yetim kayıt kalmaz).
    /// Fiyat geçmişi varlığa aittir, hesaba değil; ona dokunulmaz. Son kalan simülasyon silinemez:
    /// uygulama her zaman bir simülasyon üzerinde çalışır.
    /// </summary>
    public void Sil(int hesapId)
    {
        var hesap = Getir(hesapId);

        if (SilmeEngeli(hesapId) is { } engel)
            throw new IslemReddedildiException(engel);

        var islemler = _islemler.HesabinIslemleri(hesapId);
        var emirler = _emirler.HesabinEmirleri(hesapId);

        _kayitBirimi.TekSeferdeKaydet(() =>
        {
            // Sıra önemli değil: EF, işlem → emir → hesap bağımlılığına göre siler. Pozisyonlar hesapla birlikte
            // yüklendiği ve ilişki "cascade" olduğu için hesapla birlikte silinir.
            foreach (var islem in islemler)
                _islemler.Sil(islem);
            foreach (var emir in emirler)
                _emirler.Sil(emir);
            _hesaplar.Sil(hesap);
        });
    }

    /// <summary>
    /// Simülasyon silinemiyorsa nedenini, silinebiliyorsa null döndürür. Arayüz "Emin misiniz?" diye sormadan önce
    /// buna bakar; Sil de aynı kuralı kullanır (kural tek yerde).
    /// </summary>
    public string? SilmeEngeli(int hesapId)
    {
        var hesap = Getir(hesapId);
        return _hesaplar.Listele().Count <= 1
            ? $"'{hesap.Ad}' son kalan simülasyon olduğu için silinemez. Önce yeni bir simülasyon başlatın."
            : null;
    }

    // ---- Yardımcılar ----

    /// <summary>
    /// Simülasyon adı kuralları (tek yerde): baştaki/sondaki boşluklar kırpılır; ad boş olamaz, en fazla
    /// <see cref="AdEnUzun"/> karakter olur ve diğer simülasyonların adıyla aynı olamaz (Türkçe, büyük/küçük harf
    /// fark etmez). Kural bozuksa kullanıcıya gösterilecek mesajı, ad uygunsa null döndürür. Veritabanına bakmaz;
    /// "diğer adlar" listesini çağıran verir. Olustur ve AdDegistir de bunu kullanır.
    /// </summary>
    public static string? AdHatasi(string? ad, IEnumerable<string> digerAdlar)
    {
        if (string.IsNullOrWhiteSpace(ad))
            return "Simülasyon adı boş olamaz.";

        string temiz = ad.Trim();
        if (temiz.Length > AdEnUzun)
            return $"Simülasyon adı en fazla {AdEnUzun} karakter olabilir (şu an {temiz.Length}).";

        if (digerAdlar.Any(a => AyniAdMi(a, temiz)))
            return $"'{temiz}' adında bir simülasyon zaten var. Başka bir ad seçin.";

        return null;
    }

    /// <summary>Adı veritabanındaki diğer hesaplara göre doğrular; uygunsa kırpılmış halini döndürür.</summary>
    private string AdiDogrula(string? ad, int? haricHesapId)
    {
        var digerAdlar = _hesaplar.Listele().Where(h => h.Id != haricHesapId).Select(h => h.Ad);
        if (AdHatasi(ad, digerAdlar) is { } hata)
            throw new IslemReddedildiException(hata);
        return ad!.Trim();
    }

    /// <summary>Türkçe kurallarla, büyük/küçük harf ve baştaki/sondaki boşluk farkı gözetmeden karşılaştırır.</summary>
    private static bool AyniAdMi(string a, string b) =>
        string.Compare(a.Trim(), b.Trim(), Tr, CompareOptions.IgnoreCase) == 0;
}
