using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Kur;

/// <summary>
/// İnternetten günlük referans kur çeken servislerin ortak atası (soyut). TcmbKurServisi ve FrankfurterKurServisi
/// bundan türer; ikisi de IKurServisi olduğu için kullanan taraf hangisinin çalıştığını bilmez (çok biçimlilik).
///
/// Ortak akış (şablon metod, KurlariGetirAsync):
/// 1. Bellekteki kur hâlâ tazeyse onu ver (her fiyat güncellemesinde ağa çıkılmaz).
/// 2. (İzin verilirse) veritabanındaki taze kuru ver.
/// 3. Değilse kaynaktan çek (alt sınıfın işi: KaynaktanCekAsync), önbelleğe yaz.
/// 4. Çekilemezse SON BAŞARILI kuru kullan (bellek veya veritabanı, eski olsa bile).
///    Hiç kur yoksa KurBulunamadiException fırlar; çağıran taraf simülasyona düşer.
/// Başarısız denemeden sonra YenidenDenemeAraligi dolmadan tekrar istek atılmaz.
/// </summary>
public abstract class GunlukKurServisiTemel : KurServisiTemel
{
    private readonly IKurOnbellegi _onbellek;
    private GunlukKurlar? _bellektekiKurlar;
    private DateTime? _sonBasarisizDeneme;
    private string? _sonHata;

    protected HttpClient Http { get; }
    protected TimeProvider Zaman { get; }
    protected TimeSpan ZamanAsimi { get; }

    /// <summary>Kaynağın okunabilir adı (örn. "TCMB"). Arayüzde ve günlükte görünür.</summary>
    public abstract string KaynakAdi { get; }

    /// <summary>Çekilecek para birimleri.</summary>
    public static readonly IReadOnlyList<ParaBirimi> DesteklenenBirimler =
        new[] { ParaBirimi.USD, ParaBirimi.EUR, ParaBirimi.GBP, ParaBirimi.CHF, ParaBirimi.JPY };

    /// <summary>Başarısız bir istekten sonra yeniden denemeden önce beklenecek süre.</summary>
    public TimeSpan YenidenDenemeAraligi { get; init; } = TimeSpan.FromMinutes(5);

    protected GunlukKurServisiTemel(HttpClient http, IKurOnbellegi? onbellek, TimeProvider? zaman, TimeSpan? zamanAsimi)
    {
        Http = http;
        _onbellek = onbellek ?? new BellekKurOnbellegi();
        Zaman = zaman ?? TimeProvider.System;
        ZamanAsimi = zamanAsimi ?? TimeSpan.FromSeconds(10);
    }

    /// <summary>En son yüklenen kurlar; henüz yüklenmediyse null.</summary>
    public GunlukKurlar? SonKurlar => _bellektekiKurlar;

    /// <summary>Alt sınıfın kuralı: bu zamanda çekilmiş kur hâlâ taze mi? (Frankfurter: aynı gün, TCMB: son 1 saat)</summary>
    protected abstract bool TazeMi(DateTime cekilmeZamani, DateTime simdi);

    /// <summary>
    /// Açılışta veritabanındaki taze kur kullanılabilir mi? false ise açılışta her zaman kaynaktan bir kez çekilir,
    /// veritabanı yalnızca hata anında yedek olarak okunur.
    /// </summary>
    protected virtual bool KaliciOnbellekTazeSayilir => true;

    /// <summary>Alt sınıfın asıl işi: kaynağa gidip kurları getirmek. Hata olursa KurBulunamadiException fırlatır.</summary>
    protected abstract Task<GunlukKurlar> KaynaktanCekAsync(CancellationToken iptal);

    /// <summary>Kurları verir: taze önbellek → kaynak → son başarılı kur (bkz. sınıf açıklaması).</summary>
    public async Task<GunlukKurlar> KurlariGetirAsync(CancellationToken iptal = default)
    {
        DateTime simdi = Zaman.GetUtcNow().UtcDateTime;

        // 1) Bellekteki kur taze mi?
        if (_bellektekiKurlar is not null && TazeMi(_bellektekiKurlar.CekilmeZamani, simdi))
            return _bellektekiKurlar;

        // 2) Veritabanındaki kur taze mi? (uygulama gün içinde yeniden açıldıysa)
        if (KaliciOnbellekTazeSayilir && OnbellektenOku() is { } kayitli && TazeMi(kayitli.CekilmeZamani, simdi))
            return _bellektekiKurlar = kayitli;

        // Az önce başarısız olduysak her çağrıda tekrar istek atmayalım.
        if (_sonBasarisizDeneme is { } son && simdi - son < YenidenDenemeAraligi)
            return SonBasariliKurVeyaHata(_sonHata ?? "son deneme başarısız oldu", icHata: null);

        // 3) Kaynaktan çek.
        try
        {
            var yeni = await KaynaktanCekAsync(iptal);
            _sonBasarisizDeneme = null;
            _sonHata = null;
            OnbellegeYaz(yeni);
            return _bellektekiKurlar = yeni;
        }
        catch (KurBulunamadiException ex)
        {
            // 4) Hafta sonu/tatil, ağ hatası, bozuk yanıt: son başarılı kur varsa onu kullan.
            // Ham neden saklanır: SonBasariliKurVeyaHata "<kaynak> kurları alınamadı:" önekini kendisi ekler.
            _sonBasarisizDeneme = simdi;
            _sonHata = ex.Neden ?? ex.Message;
            return SonBasariliKurVeyaHata(_sonHata, ex);
        }
    }

    private GunlukKurlar SonBasariliKurVeyaHata(string neden, Exception? icHata)
    {
        var sonBasarili = _bellektekiKurlar ?? OnbellektenOku();
        if (sonBasarili is null)
            throw new KurBulunamadiException(KaynakAdi, neden, icHata);
        return _bellektekiKurlar = sonBasarili;
    }

    /// <summary>
    /// IKurServisi.Cevir senkron çalışır, bu yüzden ağa çıkmaz: sadece yüklenmiş kurları kullanır.
    /// Kurlar henüz yüklenmediyse KurBulunamadiException (YedekliKurServisi simülasyona düşer).
    /// </summary>
    protected override decimal TlKuruGetir(ParaBirimi paraBirimi)
    {
        if (_bellektekiKurlar is null)
            throw new KurBulunamadiException(paraBirimi, "günlük kurlar henüz yüklenmedi");
        if (!_bellektekiKurlar.TlKarsiliklari.TryGetValue(paraBirimi, out var kur))
            throw new KurBulunamadiException(paraBirimi, $"{KaynakAdi} bu para birimini sağlamıyor");
        return kur;
    }

    /// <summary>
    /// Adrese GET isteği atar ve gövdeyi metin olarak döndürür. Zaman aşımı, ağ hatası ve HTTP hata kodu
    /// KurBulunamadiException'a çevrilir. Alt sınıflar ortak kullanır.
    /// </summary>
    protected async Task<string> MetinGetirAsync(Uri adres, CancellationToken iptal)
    {
        using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal);
        sure.CancelAfter(ZamanAsimi);
        try
        {
            using var yanit = await Http.GetAsync(adres, sure.Token);
            if (!yanit.IsSuccessStatusCode)
                throw new KurBulunamadiException(KaynakAdi, $"{KaynakAdi} HTTP {(int)yanit.StatusCode} döndürdü");
            return await yanit.Content.ReadAsStringAsync(sure.Token);
        }
        catch (OperationCanceledException ex) when (!iptal.IsCancellationRequested)
        {
            throw new KurBulunamadiException(KaynakAdi, $"{KaynakAdi} {ZamanAsimi.TotalSeconds:0.#} sn içinde yanıt vermedi", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new KurBulunamadiException(KaynakAdi, $"{KaynakAdi} bağlantı hatası: {ex.Message}", ex);
        }
    }

    /// <summary>Veritabanı önbelleğindeki son kurlar (yalnızca bu kaynağın, tüm birimler tamsa); yoksa null.</summary>
    private GunlukKurlar? OnbellektenOku()
    {
        IReadOnlyList<KurKaydi> kayitlar;
        try
        {
            kayitlar = _onbellek.KurlariGetir();
        }
        catch (Exception)
        {
            return null;   // önbellek okunamıyorsa (örn. tablo yok) kaynaktan çekmeye devam edilir
        }

        var bizim = kayitlar.Where(k => k.Kaynak == KaynakAdi).ToList();
        if (bizim.Count == 0 || DesteklenenBirimler.Any(b => bizim.All(k => k.ParaBirimi != b)))
            return null;

        return new GunlukKurlar(
            bizim.Max(k => k.KurTarihi),
            bizim.Min(k => k.CekilmeZamani),   // en eski kayda göre tazelik (temkinli)
            KaynakAdi,
            bizim.ToDictionary(k => k.ParaBirimi, k => k.TlKarsiligi));
    }

    private void OnbellegeYaz(GunlukKurlar kurlar)
    {
        var kayitlar = kurlar.TlKarsiliklari
            .Select(k => new KurKaydi(k.Key, k.Value, kurlar.KurTarihi, kurlar.CekilmeZamani, kurlar.Kaynak))
            .ToList();
        try
        {
            _onbellek.Kaydet(kayitlar);
        }
        catch (Exception)
        {
            // Önbelleğe yazılamaması kurların kullanılmasını engellemez.
        }
    }
}
