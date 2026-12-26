using Lidya.Business.Gunluk;
using Lidya.Business.Motor;
using Lidya.Data.Baglam;
using Lidya.Data.Depolar;
using Lidya.Domain.Emirler;
using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;

namespace Lidya.Business.Servisler;

/// <summary>Emirler için CRUD. Emirlerin gerçekleştirilmesi de bu servis üzerinden yapılır.</summary>
public class EmirServisi
{
    private readonly EmirDeposu _emirler;
    private readonly IslemDeposu _islemler;
    private readonly KayitBirimi _kayitBirimi;
    private readonly EmirMotoru _motor;
    private readonly IUygulamaGunlugu? _gunluk;

    private const string GunlukKaynagi = "Emir";

    /// <param name="gunluk">Otomatik iptal edilen emirlerin nedenlerinin yazılacağı günlük (yoksa yazılmaz).</param>
    public EmirServisi(EmirDeposu emirler, IslemDeposu islemler, KayitBirimi kayitBirimi, EmirMotoru motor,
        IUygulamaGunlugu? gunluk = null)
    {
        _emirler = emirler;
        _islemler = islemler;
        _kayitBirimi = kayitBirimi;
        _motor = motor;
        _gunluk = gunluk;
    }

    // ---- Oluştur ----

    /// <summary>
    /// Yeni emri kaydeder. Emrin hesabı ve varlığı, aynı oturumdaki servislerden alınmış nesneler olmalıdır
    /// (HesapServisi.Getir, VarlikServisi.SembolIleGetir); emir doğrulaması emrin kendi constructor'ında yapılır.
    /// Güncel fiyatla tutar kontrolü de istenirse <see cref="EmirVerAsync"/> kullanılır.
    ///
    /// Satış emrinde kayıttan ÖNCE satılabilir adet kontrol edilir (bkz. SatisKontrolu): pozisyon − aynı varlıktaki
    /// bekleyen satışlar. İstenen adet fazlaysa SatilabilirAdetAsildiException ile reddedilir, emir kaydedilmez.
    /// Arayüzden de asistanın taslağından da gelen her emir bu metottan geçer.
    /// </summary>
    public Emir EmirVer(Emir emir)
    {
        if (emir.Durum != EmirDurumu.Bekliyor)
            throw new GecersizEmirException("Sadece bekleyen bir emir verilebilir.");

        if (emir.Yon == EmirYonu.Sat)
            SatisKontrolu.Dogrula(emir, emir.Hesap.Id == 0 ? [] : _emirler.HesabinEmirleri(emir.Hesap.Id));

        _kayitBirimi.TekSeferdeKaydet(() => _emirler.Ekle(emir));
        return emir;
    }

    /// <summary>
    /// Emri, veritabanına YAZMADAN önce motorun ön kontrolünden geçirir (kurallar + güncel fiyatla tutar en az
    /// 1 kuruş mu?), sonra kaydeder. Uymayan emir GecersizEmirException ile reddedilir ve hiç kaydedilmez.
    /// Arayüz bu metodu kullanır.
    /// </summary>
    public async Task<Emir> EmirVerAsync(Emir emir)
    {
        await _motor.OnKontrolAsync(emir);
        return EmirVer(emir);
    }

    /// <summary>Emir formunun önizlemesi için hesabın her varlıktaki satılabilir adedi (bkz. SatisKontrolu).</summary>
    public IReadOnlyDictionary<string, SatilabilirAdet> SatilabilirAdetler(Hesap hesap) =>
        SatisKontrolu.HepsiniHesapla(hesap, _emirler.HesabinEmirleri(hesap.Id));

    /// <summary>
    /// Veritabanındaki, satılabilir adet kuralına UYMAYAN bekleyen satış emirleri (tüm simülasyonlar).
    /// Yalnızca listeler; hiçbir emri iptal etmez. Ne yapılacağına kullanıcı karar verir.
    /// </summary>
    public IReadOnlyList<UymayanSatisEmri> KuralaUymayanSatislar() =>
        _emirler.BekleyenleriGetir()
            .GroupBy(e => e.HesapId)
            .SelectMany(g => SatisKontrolu.UymayanBekleyenSatislar(g.First().Hesap, g))
            .ToList();

    // ---- Oku ----

    /// <summary>
    /// Emir verilmeden önce tahmini tutar (asistanın emir taslağı). Emri KAYDETMEZ ve motora eklemez; yalnızca hesaplar.
    /// </summary>
    public Task<EmirTahmini> TahminEtAsync(Emir emir) => _motor.TahminEtAsync(emir);

    public IReadOnlyList<Emir> BekleyenleriListele() => _emirler.BekleyenleriGetir();

    public IReadOnlyList<Emir> HesabinEmirleri(int hesapId) => _emirler.HesabinEmirleri(hesapId);

    public Emir Getir(int emirId) =>
        _emirler.IdIleGetir(emirId) ?? throw new KayitBulunamadiException("Emir", emirId);

    // ---- Güncelle ----

    /// <summary>
    /// Emrin değiştirilebilen tek özelliği durumudur: kullanıcı bekleyen emri iptal edebilir.
    /// Adet veya fiyat değiştirmek isteyen, emri iptal edip yenisini verir (gerçek borsalardaki gibi).
    /// </summary>
    public void IptalEt(int emirId)
    {
        var emir = Getir(emirId);
        _kayitBirimi.TekSeferdeKaydet(() =>
        {
            emir.IptalEt(EmirMotoru.KullaniciIptalNedeni);   // sadece Bekliyor durumunda çalışır
            _emirler.Guncelle(emir);
        });
    }

    /// <summary>
    /// Kullanıcının seçtiği emirleri iptal eder (asistanın iptal kartındaki "İptal et" düğmesi). Kayıt SİLİNMEZ:
    /// durum "İptal edildi", neden "Kullanıcı iptali" olur. Kurallar:
    ///   - Emir yalnızca verilen simülasyona (hesaba) aitse iptal edilir; başka simülasyonun emri hiç değişmez.
    ///   - Yalnızca "Bekliyor" durumundaki emir iptal edilir. Bu arada gerçekleşmiş ya da zaten iptal edilmiş emir
    ///     için anlaşılır bir neden döner (ör. "gerçekleşmiş emir iptal edilemez").
    /// Her emir ayrı kaydedilir; biri iptal edilemese de diğerleri edilir. Hata fırlatmaz (kayıt hatası hariç),
    /// her emrin sonucunu döner.
    /// </summary>
    public IReadOnlyList<EmirIptalSonucu> KullaniciIptaliYap(int hesapId, IEnumerable<int> emirIdleri)
    {
        var hesabinEmirleri = _emirler.HesabinEmirleri(hesapId).ToDictionary(e => e.Id);
        var sonuclar = new List<EmirIptalSonucu>();

        foreach (int id in emirIdleri.Distinct())
        {
            if (!hesabinEmirleri.TryGetValue(id, out var emir))
            {
                sonuclar.Add(new EmirIptalSonucu(id, null, false, "Bu emir açık simülasyona ait değil; iptal edilmedi."));
                continue;
            }
            if (IptalEngeli(emir) is { } engel)
            {
                sonuclar.Add(new EmirIptalSonucu(id, emir.Varlik.Sembol, false, engel));
                continue;
            }

            _kayitBirimi.TekSeferdeKaydet(() =>
            {
                emir.IptalEt(EmirMotoru.KullaniciIptalNedeni);
                _emirler.Guncelle(emir);
            });
            _gunluk?.Yaz(GunlukKaynagi, $"#{emir.Id} {emir.Varlik.Sembol} {emir.Yon} {emir.Adet} kullanıcı tarafından iptal edildi.");
            sonuclar.Add(new EmirIptalSonucu(id, emir.Varlik.Sembol, true, null));
        }

        return sonuclar;
    }

    /// <summary>
    /// Emir iptal edilemiyorsa kullanıcıya gösterilecek neden, edilebiliyorsa null. Yalnızca bekleyen emir iptal edilir.
    /// </summary>
    public static string? IptalEngeli(Emir emir) => emir.Durum switch
    {
        EmirDurumu.Bekliyor => null,
        EmirDurumu.Gerceklesti => $"No {emir.Id} {emir.Varlik.Sembol} emri gerçekleşmiş; gerçekleşmiş emir iptal edilemez.",
        _ => $"No {emir.Id} {emir.Varlik.Sembol} emri zaten iptal edilmiş.",
    };

    // ---- Sil ----

    /// <summary>Gerçekleşmiş emir silinemez, çünkü işlem geçmişi ona bağlıdır.</summary>
    public void Sil(int emirId)
    {
        var emir = Getir(emirId);
        if (emir.Durum == EmirDurumu.Gerceklesti)
            throw new IslemReddedildiException("Gerçekleşmiş emir silinemez; işlem geçmişine bağlı.");

        _kayitBirimi.TekSeferdeKaydet(() => _emirler.Sil(emir));
    }

    // ---- Emirleri işle ----

    /// <summary>
    /// Veritabanındaki bekleyen emirleri güncel fiyatla işler ve sonucu kaydeder.
    /// Her emir AYRI bir kaydetme biriminde yazılır: emrin durumu, hesap bakiyesi, pozisyon ve
    /// işlem kaydı ya birlikte kaydedilir ya hiçbiri. Bir emirdeki hata diğerlerini (başka simülasyonlardakiler
    /// dahil) asla durdurmaz: motor hiçbir hatayı dışarı taşımaz, kayıt hatasında da döngü kalan emirlerle sürer.
    /// </summary>
    public async Task<IReadOnlyList<IsleyisSonucu>> BekleyenleriIsleAsync()
    {
        var fiyatOnbellegi = new Dictionary<string, decimal>();   // aynı varlığın fiyatı bu turda bir kez alınır
        var sonuclar = new List<IsleyisSonucu>();
        var denenenler = new HashSet<int>();                       // bu turda işlenmeye çalışılan emirler
        var sira = new Queue<Emir>(_emirler.BekleyenleriGetir());

        while (sira.TryDequeue(out var emir))
        {
            denenenler.Add(emir.Id);

            // Motor emri bellekte işler (bakiye, pozisyon, emir durumu değişir) ve sonucu döner. Hata fırlatmaz.
            var sonuc = await _motor.EmirIsleAsync(emir, fiyatOnbellegi);

            // Sadece gerçekleşen veya iptal edilen emirde veritabanına yazılacak bir şey var.
            if (sonuc.Durum is IsleyisDurumu.Gerceklesti or IsleyisDurumu.IptalEdildi)
            {
                try
                {
                    // Bellekteki tüm değişiklikler + yeni işlem kaydı tek SaveChanges, tek transaction.
                    _kayitBirimi.TekSeferdeKaydet(() =>
                    {
                        if (sonuc.Islem is not null)
                            _islemler.Ekle(sonuc.Islem);
                    });
                }
                catch (VeriKaydedilemediException ex)
                {
                    // Veritabanı değişmedi (geri alındı) ve KayitBirimi EF takibini temizledi; elimizdeki nesneler
                    // artık geçersiz. Kalan emirler veritabanından TAZE okunur, bu turda denenenler atlanır.
                    sonuclar.Add(sonuc with { Durum = IsleyisDurumu.Islenemedi, Islem = null, HataMesaji = ex.Message });
                    _gunluk?.Yaz(GunlukKaynagi, $"#{emir.Id} {emir.Varlik.Sembol} kaydedilemedi: {ex.Message}");
                    sira = new Queue<Emir>(_emirler.BekleyenleriGetir().Where(e => !denenenler.Contains(e.Id)));
                    continue;
                }

                if (sonuc.Durum == IsleyisDurumu.IptalEdildi)
                    _gunluk?.Yaz(GunlukKaynagi, $"#{emir.Id} {emir.Varlik.Sembol} {emir.Yon} {emir.Adet} iptal edildi: {sonuc.HataMesaji}");
            }

            sonuclar.Add(sonuc);
        }

        return sonuclar;
    }

    // ---- Açılış onarımı ----

    /// <summary>
    /// Açılışta bekleyen emirleri tarar: bugünkü kurallara uymayan ya da tutarı kuruşa yuvarlanınca sıfıra düşen
    /// ("zehirli") emirler iptal edilir, nedeni emre ve günlüğe yazılır. Eski sürümde kaydedilmiş, her turda hata
    /// veren emirleri temizlemek içindir. İptal edilen emirlerin açıklamalarını döner (boşsa onarım gerekmedi).
    /// </summary>
    public async Task<IReadOnlyList<string>> BozukEmirleriOnarAsync()
    {
        var onarilanlar = new List<string>();

        foreach (var emir in _emirler.BekleyenleriGetir())
        {
            string? neden = null;
            try
            {
                await _motor.OnKontrolAsync(emir);
            }
            catch (GecersizEmirException ex)
            {
                neden = ex.Message;
            }
            catch (Exception ex)
            {
                neden = $"{ex.GetType().Name}: {ex.Message}";
            }

            if (neden is null)
                continue;

            try
            {
                _kayitBirimi.TekSeferdeKaydet(() =>
                {
                    emir.IptalEt($"Açılış onarımı: {neden}");
                    _emirler.Guncelle(emir);
                });
            }
            catch (VeriKaydedilemediException ex)
            {
                _gunluk?.Yaz(GunlukKaynagi, $"#{emir.Id} onarılamadı: {ex.Message}");
                break;   // EF takibi temizlendi; kalanlar bir sonraki açılışta (ya da motorda) ele alınır
            }

            string metin = $"#{emir.Id} {emir.Varlik.Sembol} {emir.Yon} {emir.Adet} iptal edildi: {neden}";
            _gunluk?.Yaz(GunlukKaynagi, "Açılış onarımı — " + metin);
            onarilanlar.Add(metin);
        }

        return onarilanlar;
    }
}
