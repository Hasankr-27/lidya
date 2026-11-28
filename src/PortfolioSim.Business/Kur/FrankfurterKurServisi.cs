using System.Text.Json;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Kur;

/// <summary>
/// Frankfurter API'sinden (api.frankfurter.dev, ücretsiz, anahtar istemez) TCMB'nin günlük referans kurlarını çeker:
/// USD, EUR, GBP, CHF ve JPY'nin TL karşılığı.
///
/// ÖNEMLİ: Bunlar ANLIK piyasa fiyatı değil, GÜNLÜK referans kurlarıdır. TCMB iş günlerinde yayınlar;
/// hafta sonu ve tatilde son iş gününün kuru döner. Bu yüzden günde bir kez çekmek yeterlidir:
/// sonuç bellekte ve (verilirse) veritabanında saklanır, aynı gün içinde tekrar istek atılmaz.
///
/// Hata (ağ, zaman aşımı, 500, bozuk JSON) olursa KurBulunamadiException fırlatılır; çağıran taraf
/// simülasyona düşebilir (bkz. YedekliKurServisi).
/// </summary>
public class FrankfurterKurServisi : KurServisiTemel
{
    public const string KaynakAdi = "Frankfurter/TCMB";
    public static readonly Uri VarsayilanAdres = new("https://api.frankfurter.dev/");

    /// <summary>Çekilen para birimleri. Hepsi TCMB'nin yayın listesinde var.</summary>
    public static readonly IReadOnlyList<ParaBirimi> DesteklenenBirimler =
        new[] { ParaBirimi.USD, ParaBirimi.EUR, ParaBirimi.GBP, ParaBirimi.CHF, ParaBirimi.JPY };

    private static readonly JsonSerializerOptions JsonAyarlari = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _http;
    private readonly IKurOnbellegi _onbellek;
    private readonly TimeProvider _zaman;
    private readonly Uri _temelAdres;
    private readonly TimeSpan _zamanAsimi;

    private GunlukKurlar? _bellektekiKurlar;

    /// <param name="http">İstekleri gönderen istemci. Testlerde sahte bir HttpMessageHandler ile kurulur.</param>
    /// <param name="onbellek">Verilmezse sadece bellekte saklanır.</param>
    /// <param name="zaman">"Bugün" nedir? Testlerde sabit zaman verilir.</param>
    /// <param name="zamanAsimi">Tek bir isteğin en fazla bekleme süresi (varsayılan 10 sn).</param>
    public FrankfurterKurServisi(HttpClient http, IKurOnbellegi? onbellek = null, TimeProvider? zaman = null,
        Uri? temelAdres = null, TimeSpan? zamanAsimi = null)
    {
        _http = http;
        _onbellek = onbellek ?? new BellekKurOnbellegi();
        _zaman = zaman ?? TimeProvider.System;
        _temelAdres = temelAdres ?? VarsayilanAdres;
        _zamanAsimi = zamanAsimi ?? TimeSpan.FromSeconds(10);
    }

    /// <summary>En son yüklenen kurlar; henüz yüklenmediyse null.</summary>
    public GunlukKurlar? SonKurlar => _bellektekiKurlar;

    /// <summary>
    /// Bugünün kurlarını verir. Sırayla: bellek → veritabanı önbelleği → API.
    /// API'ye günde en fazla bir kez gidilir.
    /// </summary>
    public async Task<GunlukKurlar> KurlariGetirAsync(CancellationToken iptal = default)
    {
        DateOnly bugun = Bugun();

        // 1) Bellekte bugün çekilmiş kurlar varsa onları kullan.
        if (_bellektekiKurlar is not null && DateOnly.FromDateTime(_bellektekiKurlar.CekilmeZamani) == bugun)
            return _bellektekiKurlar;

        // 2) Veritabanında bugün çekilmiş kurlar varsa onları kullan (uygulama gün içinde yeniden açıldıysa).
        var kayitli = OnbellektenOku(bugun);
        if (kayitli is not null)
            return _bellektekiKurlar = kayitli;

        // 3) Yoksa API'den çek, sakla.
        var yeni = await ApidenCekAsync(iptal);
        OnbellegeYaz(yeni);
        return _bellektekiKurlar = yeni;
    }

    /// <summary>
    /// IKurServisi.Cevir senkron çalışır, bu yüzden ağa çıkmaz: sadece yüklenmiş kurları kullanır.
    /// Kurlar henüz yüklenmediyse (KurlariGetirAsync çağrılmadıysa veya başarısız olduysa) KurBulunamadiException.
    /// </summary>
    protected override decimal TlKuruGetir(ParaBirimi paraBirimi)
    {
        if (_bellektekiKurlar is null)
            throw new KurBulunamadiException(paraBirimi, "günlük kurlar henüz yüklenmedi");
        if (!_bellektekiKurlar.TlKarsiliklari.TryGetValue(paraBirimi, out var kur))
            throw new KurBulunamadiException(paraBirimi, $"{KaynakAdi} bu para birimini sağlamıyor");
        return kur;
    }

    private DateOnly Bugun() => DateOnly.FromDateTime(_zaman.GetUtcNow().UtcDateTime);

    private async Task<GunlukKurlar> ApidenCekAsync(CancellationToken iptal)
    {
        var kurlar = new Dictionary<ParaBirimi, decimal>();
        DateOnly kurTarihi = default;

        // Her para birimi için tek bir küçük istek: GET /v2/providers/tcmb/rate/usd/try
        // Yanıt: {"date":"2026-11-27","base":"USD","quote":"TRY","rate":50.63215}
        foreach (var birim in DesteklenenBirimler)
        {
            var yanit = await TekKurCekAsync(birim, iptal);
            kurlar[birim] = yanit.Kur;
            if (yanit.Tarih > kurTarihi)
                kurTarihi = yanit.Tarih;
        }

        return new GunlukKurlar(kurTarihi, _zaman.GetUtcNow().UtcDateTime, KaynakAdi, kurlar);
    }

    private async Task<(decimal Kur, DateOnly Tarih)> TekKurCekAsync(ParaBirimi birim, CancellationToken iptal)
    {
        var adres = new Uri(_temelAdres, $"v2/providers/tcmb/rate/{birim.ToString().ToLowerInvariant()}/try");

        // Kendi zaman aşımımız: istek bu süreyi aşarsa iptal edilir.
        using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal);
        sure.CancelAfter(_zamanAsimi);

        string govde;
        try
        {
            using var yanit = await _http.GetAsync(adres, sure.Token);
            if (!yanit.IsSuccessStatusCode)
                throw new KurBulunamadiException(birim, $"{KaynakAdi} HTTP {(int)yanit.StatusCode} döndürdü");
            govde = await yanit.Content.ReadAsStringAsync(sure.Token);
        }
        catch (OperationCanceledException ex) when (!iptal.IsCancellationRequested)
        {
            throw new KurBulunamadiException(birim, $"{KaynakAdi} {_zamanAsimi.TotalSeconds:0.#} sn içinde yanıt vermedi", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new KurBulunamadiException(birim, $"{KaynakAdi} bağlantı hatası: {ex.Message}", ex);
        }

        return YanitiCozumle(birim, govde);
    }

    /// <summary>JSON yanıtını okur ve beklenen biçimde olduğunu kontrol eder.</summary>
    private static (decimal Kur, DateOnly Tarih) YanitiCozumle(ParaBirimi birim, string govde)
    {
        KurYaniti? yanit;
        try
        {
            yanit = JsonSerializer.Deserialize<KurYaniti>(govde, JsonAyarlari);
        }
        catch (JsonException ex)
        {
            throw new KurBulunamadiException(birim, "yanıt geçerli JSON değil", ex);
        }

        if (yanit is null
            || !string.Equals(yanit.Base, birim.ToString(), StringComparison.OrdinalIgnoreCase)
            || !string.Equals(yanit.Quote, "TRY", StringComparison.OrdinalIgnoreCase)
            || yanit.Rate <= 0
            || !DateOnly.TryParseExact(yanit.Date, "yyyy-MM-dd", out var tarih))
        {
            throw new KurBulunamadiException(birim, "yanıt beklenen biçimde değil");
        }

        return (yanit.Rate, tarih);
    }

    private GunlukKurlar? OnbellektenOku(DateOnly bugun)
    {
        IReadOnlyList<KurKaydi> kayitlar;
        try
        {
            kayitlar = _onbellek.KurlariGetir();
        }
        catch (Exception)
        {
            return null;   // önbellek okunamıyorsa (örn. tablo yok) API'den çekmeye devam edilir
        }

        // Tüm para birimleri bugün çekilmiş olmalı; eksik veya eskiyse önbellek geçersiz.
        var bugunku = kayitlar.Where(k => DateOnly.FromDateTime(k.CekilmeZamani) == bugun).ToList();
        if (DesteklenenBirimler.Any(b => bugunku.All(k => k.ParaBirimi != b)))
            return null;

        var ilk = bugunku[0];
        return new GunlukKurlar(
            bugunku.Max(k => k.KurTarihi),
            ilk.CekilmeZamani,
            ilk.Kaynak,
            bugunku.ToDictionary(k => k.ParaBirimi, k => k.TlKarsiligi));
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
            // Önbelleğe yazılamaması kurların kullanılmasını engellemez; sadece yarın değil bugün tekrar çekilebilir.
        }
    }

    /// <summary>Frankfurter'in tek kur yanıtı.</summary>
    private record KurYaniti(string? Date, string? Base, string? Quote, decimal Rate);
}
