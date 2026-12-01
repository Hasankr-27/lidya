using System.Globalization;
using System.Net;
using System.Text.Json;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Fiyat;

/// <summary>
/// ABD hisselerinin (Piyasa.ABD) gerçek fiyatını Finnhub'dan alır: GET https://finnhub.io/api/v1/quote?symbol=AAPL
///
/// API anahtarı: FINNHUB_API_KEY ortam değişkeninden okunur; koda ve repoya YAZILMAZ. Anahtar URL'ye değil
/// "X-Finnhub-Token" başlığına konur (Finnhub ikisini de kabul eder), böylece adres günlüğe düşse bile anahtar görünmez.
///
/// Gerçek fiyat REFERANS değerdir; gün içi hareket simülasyonla bu fiyatın etrafında üretilir (ReferansliFiyatSaglayiciTemel).
/// Borsa kapalıyken Finnhub hep aynı fiyatı verir; ekrandaki fiyat yine de canlı görünür ama anlık piyasa fiyatı değildir.
///
/// Ücretsiz plan dakikada ~60 istek: sembol başına 30 sn önbellek ve dakikalık hız sınırlayıcı var.
/// 429, ağ hatası, zaman aşımı, geçersiz JSON: FiyatAlinamadiException (429 için HizSiniriAsildiException);
/// BilesikFiyatSaglayici yakalayıp simülasyona düşer.
/// </summary>
public class FinnhubFiyatSaglayici : ReferansliFiyatSaglayiciTemel
{
    public const string Ad = "Finnhub";
    public const string AnahtarOrtamDegiskeni = "FINNHUB_API_KEY";
    public static readonly Uri VarsayilanAdres = new("https://finnhub.io/api/v1/");

    /// <summary>Bir sembolün fiyatı bu süre boyunca önbellekten verilir.</summary>
    public static readonly TimeSpan OnbellekSuresi = TimeSpan.FromSeconds(30);

    /// <summary>Sunucu 429 döndürürse tüm istekler bu süre durdurulur.</summary>
    public static readonly TimeSpan HizSiniriBeklemesi = TimeSpan.FromMinutes(1);

    private static readonly JsonSerializerOptions JsonAyarlari = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _http;
    private readonly string? _anahtar;
    private readonly TimeProvider _zaman;
    private readonly TimeSpan _zamanAsimi;
    private readonly Uri _temelAdres;
    private readonly int _dakikadaEnFazlaIstek;

    // Sembol → son başarılı yanıt ve alındığı an.
    private readonly Dictionary<string, (ReferansFiyat Fiyat, DateTime Zaman)> _onbellek = new(StringComparer.OrdinalIgnoreCase);
    // Sembol → son başarısız deneme (hatadan sonra her tick'te tekrar istek atmamak için).
    private readonly Dictionary<string, (string Hata, DateTime Zaman)> _sonHatalar = new(StringComparer.OrdinalIgnoreCase);
    // Son bir dakikada atılan isteklerin zamanları (kayan pencere hız sınırlayıcı).
    private readonly Queue<DateTime> _istekZamanlari = new();
    private DateTime? _hizSiniriBitis;

    public override string KaynakAdi => $"{Ad} + simüle gün içi hareket";

    /// <summary>Anahtar tanımlı mı? Tanımlı değilse uygulama bu sağlayıcıyı hiç kaydetmez (sessizce simülasyon).</summary>
    public bool AnahtarVar => _anahtar is not null;

    /// <param name="anahtar">Finnhub API anahtarı; null/boşsa her istek FiyatAlinamadiException verir. Bkz. AnahtariOku.</param>
    /// <param name="dakikadaEnFazlaIstek">Hız sınırı. Ücretsiz plan ~60; pay bırakmak için varsayılan 50.</param>
    public FinnhubFiyatSaglayici(HttpClient http, SimuleFiyatSaglayici piyasa, string? anahtar,
        TimeProvider? zaman = null, TimeSpan? zamanAsimi = null, int dakikadaEnFazlaIstek = 50, Uri? temelAdres = null)
        : base(piyasa)
    {
        if (dakikadaEnFazlaIstek <= 0)
            throw new ArgumentOutOfRangeException(nameof(dakikadaEnFazlaIstek), "Hız sınırı sıfırdan büyük olmalı.");

        _http = http;
        _anahtar = string.IsNullOrWhiteSpace(anahtar) ? null : anahtar.Trim();
        _zaman = zaman ?? TimeProvider.System;
        _zamanAsimi = zamanAsimi ?? TimeSpan.FromSeconds(10);
        _dakikadaEnFazlaIstek = dakikadaEnFazlaIstek;
        _temelAdres = temelAdres ?? VarsayilanAdres;
    }

    /// <summary>Anahtarı FINNHUB_API_KEY ortam değişkeninden okur; tanımlı değilse null.</summary>
    public static string? AnahtariOku()
    {
        string? deger = Environment.GetEnvironmentVariable(AnahtarOrtamDegiskeni);
        return string.IsNullOrWhiteSpace(deger) ? null : deger.Trim();
    }

    protected override async Task<ReferansFiyat> ReferansFiyatAlAsync(Varlik varlik)
    {
        string sembol = varlik.Sembol;
        if (varlik.Piyasa != Piyasa.ABD)
            throw new FiyatAlinamadiException(sembol, "Finnhub sadece ABD hisseleri için kullanılır");
        if (_anahtar is null)
            throw new FiyatAlinamadiException(sembol, $"{AnahtarOrtamDegiskeni} tanımlı değil");

        DateTime simdi = _zaman.GetUtcNow().UtcDateTime;

        // 1) Son 30 sn içinde alınmış fiyat varsa istek atma.
        if (_onbellek.TryGetValue(sembol, out var kayit) && simdi - kayit.Zaman < OnbellekSuresi)
            return kayit.Fiyat;

        // 2) Az önce hata aldıysak 30 sn dolmadan tekrar deneme (her tick'te istek olmasın).
        if (_sonHatalar.TryGetValue(sembol, out var hata) && simdi - hata.Zaman < OnbellekSuresi)
            throw new FiyatAlinamadiException(sembol, hata.Hata);

        // 3) Hız sınırı: sunucu 429 dediyse ya da son bir dakikada sınıra ulaştıysak bekle.
        //    Önbellekte eski bir fiyat varsa onu kullanmak simülasyona düşmekten iyidir (zaten referans değer).
        if (HizSiniriDolduMu(simdi, out var bekleme))
        {
            if (kayit.Fiyat is not null)
                return kayit.Fiyat;
            throw new HizSiniriAsildiException(sembol, $"Finnhub istek sınırı doldu, {bekleme.TotalSeconds:0} sn sonra tekrar denenecek", bekleme);
        }

        // 4) İstek at.
        try
        {
            _istekZamanlari.Enqueue(simdi);
            var fiyat = YanitiCozumle(sembol, await QuoteGetirAsync(sembol, simdi));
            _onbellek[sembol] = (fiyat, simdi);
            _sonHatalar.Remove(sembol);
            return fiyat;
        }
        catch (FiyatAlinamadiException ex)
        {
            _sonHatalar[sembol] = (ex.Message, simdi);
            throw;
        }
    }

    /// <summary>Kayan pencere: son 60 sn'deki istek sayısı sınıra ulaştı mı, ya da 429 beklemesi sürüyor mu?</summary>
    private bool HizSiniriDolduMu(DateTime simdi, out TimeSpan bekleme)
    {
        if (_hizSiniriBitis is { } bitis && simdi < bitis)
        {
            bekleme = bitis - simdi;
            return true;
        }

        while (_istekZamanlari.Count > 0 && simdi - _istekZamanlari.Peek() >= TimeSpan.FromMinutes(1))
            _istekZamanlari.Dequeue();

        if (_istekZamanlari.Count >= _dakikadaEnFazlaIstek)
        {
            bekleme = TimeSpan.FromMinutes(1) - (simdi - _istekZamanlari.Peek());
            return true;
        }

        bekleme = TimeSpan.Zero;
        return false;
    }

    private async Task<string> QuoteGetirAsync(string sembol, DateTime simdi)
    {
        using var istek = new HttpRequestMessage(HttpMethod.Get, new Uri(_temelAdres, $"quote?symbol={Uri.EscapeDataString(sembol)}"));
        istek.Headers.Add("X-Finnhub-Token", _anahtar);

        using var sure = new CancellationTokenSource(_zamanAsimi);
        try
        {
            using var yanit = await _http.SendAsync(istek, sure.Token);

            if (yanit.StatusCode == HttpStatusCode.TooManyRequests)
            {
                _hizSiniriBitis = simdi + HizSiniriBeklemesi;
                throw new HizSiniriAsildiException(sembol, "Finnhub HTTP 429 (istek sınırı aşıldı)", HizSiniriBeklemesi);
            }
            if (yanit.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new FiyatAlinamadiException(sembol, $"Finnhub HTTP {(int)yanit.StatusCode} (API anahtarı geçersiz veya yetkisiz)");
            if (!yanit.IsSuccessStatusCode)
                throw new FiyatAlinamadiException(sembol, $"Finnhub HTTP {(int)yanit.StatusCode} döndürdü");

            return await yanit.Content.ReadAsStringAsync(sure.Token);
        }
        catch (OperationCanceledException ex)
        {
            throw new FiyatAlinamadiException(sembol, $"Finnhub {_zamanAsimi.TotalSeconds:0.#} sn içinde yanıt vermedi", ex);
        }
        catch (HttpRequestException ex)
        {
            // Hata mesajında anahtar geçmesin diye maskelenir.
            throw new FiyatAlinamadiException(sembol, $"Finnhub bağlantı hatası: {Maskele(ex.Message)}", ex);
        }
    }

    /// <summary>
    /// Yanıt örneği: {"c":261.74,"d":0.5,"dp":0.19,"h":263.31,"l":260.68,"o":261.07,"pc":261.24,"t":1764277200}
    /// c = son fiyat, t = son işlemin zamanı (Unix sn). Bilinmeyen sembolde Finnhub c=0 döndürür.
    /// </summary>
    private static ReferansFiyat YanitiCozumle(string sembol, string govde)
    {
        QuoteYaniti? yanit;
        try
        {
            yanit = JsonSerializer.Deserialize<QuoteYaniti>(govde, JsonAyarlari);
        }
        catch (JsonException ex)
        {
            throw new FiyatAlinamadiException(sembol, "Finnhub yanıtı geçerli JSON değil", ex);
        }

        if (yanit?.C is not { } fiyat || fiyat <= 0)
            throw new FiyatAlinamadiException(sembol, "Finnhub fiyat döndürmedi (sembol bilinmiyor olabilir)");

        // Damga: işlem zamanı + fiyat. Borsa kapalıyken ikisi de değişmez, simülasyon yeniden sabitlenmez.
        string damga = $"{yanit.T ?? 0}:{fiyat.ToString(CultureInfo.InvariantCulture)}";
        return new ReferansFiyat(fiyat, damga);
    }

    private string Maskele(string metin) => _anahtar is null ? metin : metin.Replace(_anahtar, "***");

    private record QuoteYaniti(decimal? C, long? T);
}
