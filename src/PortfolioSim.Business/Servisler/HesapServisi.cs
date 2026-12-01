using System.Globalization;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Servisler;

/// <summary>
/// Hesaplar (arayüzde "simülasyon") için CRUD, para işlemleri ve simülasyonlar arası geçiş.
/// Arayüz veritabanına değil bu servise konuşur.
/// </summary>
public class HesapServisi
{
    /// <summary>Yeni simülasyonlara önerilen adın başı: "Simülasyon 1", "Simülasyon 2"...</summary>
    public const string VarsayilanAdOnEki = "Simülasyon";

    /// <summary>Veritabanındaki sütun sınırıyla aynı (PortfolioSimContext: HasMaxLength(100)).</summary>
    public const int AdEnUzun = 100;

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

    /// <summary>Yeni hesap açar. Ad boş olamaz ve başka bir hesabın adıyla aynı olamaz.</summary>
    public Hesap Olustur(string ad, ParaBirimi paraBirimi = ParaBirimi.TRY)
    {
        AdiDogrula(ad, haricHesapId: null);
        var hesap = new Hesap(ad, paraBirimi);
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
            catch (PortfoySimException)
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

    /// <summary>Yeniden adlandırma. Ad boş olamaz ve başka bir hesabın adıyla aynı olamaz.</summary>
    public void AdDegistir(int hesapId, string yeniAd)
    {
        var hesap = Getir(hesapId);
        AdiDogrula(yeniAd, haricHesapId: hesapId);
        _kayitBirimi.TekSeferdeKaydet(() =>
        {
            hesap.AdDegistir(yeniAd);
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

    /// <summary>Ad kuralları: boş olamaz, çok uzun olamaz, başka hesabın adıyla aynı olamaz (büyük/küçük harf fark etmez).</summary>
    private void AdiDogrula(string? ad, int? haricHesapId)
    {
        if (string.IsNullOrWhiteSpace(ad))
            throw new IslemReddedildiException("Simülasyon adı boş olamaz.");

        string temiz = ad.Trim();
        if (temiz.Length > AdEnUzun)
            throw new IslemReddedildiException($"Simülasyon adı en fazla {AdEnUzun} karakter olabilir.");

        if (_hesaplar.Listele().Any(h => h.Id != haricHesapId && AyniAdMi(h.Ad, temiz)))
            throw new IslemReddedildiException($"'{temiz}' adında bir simülasyon zaten var. Başka bir ad seçin.");
    }

    /// <summary>Türkçe kurallarla, büyük/küçük harf ve baştaki/sondaki boşluk farkı gözetmeden karşılaştırır.</summary>
    private static bool AyniAdMi(string a, string b) =>
        string.Compare(a.Trim(), b.Trim(), Tr, CompareOptions.IgnoreCase) == 0;
}
