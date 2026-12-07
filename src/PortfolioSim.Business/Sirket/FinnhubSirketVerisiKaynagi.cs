using System.Globalization;
using System.Net;
using System.Text.Json;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Sirket;

/// <summary>
/// ABD hisseleri (Piyasa.ABD) için Finnhub'dan şirket verisi alır. Dört uç kullanılır:
///   GET company-news?symbol=AAPL&amp;from=YYYY-MM-DD&amp;to=YYYY-MM-DD  → son 7 günün haberleri (en fazla 5 başlık;
///       Finnhub bu ucu yalnızca Kuzey Amerika şirketleri için sunar)
///   GET stock/recommendation?symbol=AAPL                         → analist tavsiye eğilimi (al/tut/sat sayıları, dönemiyle)
///   GET stock/metric?symbol=AAPL&amp;metric=all                     → temel veriler (F/K, 52 hafta en yüksek/en düşük)
///   GET stock/price-target?symbol=AAPL                           → analistlerin konsensüs fiyat hedefi (ücretsiz planda
///       kapalıdır: HTTP 403)
///
/// Anahtar FINNHUB_API_KEY'den okunur (FinnhubFiyatSaglayici ile aynı) ve "X-Finnhub-Token" başlığına konur.
/// Kurallar:
///   - BIST ve döviz varlıklarında hiç istek atılmaz (SirketVerisi.Desteklenmeyen).
///   - Her uç için sembol başına 30 dakikalık önbellek (yalnızca başarılı yanıtlar saklanır).
///   - Hız sınırı: dakikada en fazla N istek; sunucu 429 derse 1 dakika hiç istek atılmaz.
///   - HTTP 403 = uç planda kapalı: KapaliUcKaydi'na yazılır (uygulamada veritabanına), 7 gün boyunca, uygulama
///     yeniden açılsa bile o uca istek atılmaz; sonuç "planda kapalı" olur ve kart sakin bir not gösterir.
///   - HTTP 401 = anahtar geçersiz: 30 dakika o uca istek atılmaz (anahtar düzeltilebilir, kalıcı yazılmaz).
///   - Hata FIRLATILMAZ: 429, 401/403, ağ hatası, zaman aşımı, bozuk JSON → o uç "alınamadı (neden)" olur,
///     diğer uçlar etkilenmez. Uygulama çökmez; asistan "bu veriye ulaşamadım" der.
/// </summary>
public sealed class FinnhubSirketVerisiKaynagi : ISirketVerisiKaynagi
{
    public const string Kaynak = "Finnhub";
    public const int HaberGunSayisi = 7;
    public const int EnFazlaHaber = 5;

    public static readonly TimeSpan OnbellekSuresi = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Dakikada en fazla istek. Ücretsiz plan anahtar başına ~60/dk. Fiyat sağlayıcısı 5 ABD hissesini 30 sn önbellekle
    /// çeker (en fazla ~10/dk); geriye kalan payın yarısı buraya verilir: 10 + 30 = 40, sınırın altında.
    /// Önceki değer 10'du: piyasa görünümü 5 analist isteği harcayınca birkaç değerlendirmeden sonra haber isteği
    /// uygulamanın kendi sınırına takılıyor, Finnhub'a hiç gitmeden "ulaşılamadı" oluyordu.
    /// </summary>
    public const int VarsayilanDakikalikSinir = 30;
    public static readonly TimeSpan HizSiniriBeklemesi = TimeSpan.FromMinutes(1);

    /// <summary>Planda kapalı uçların sakin açıklaması (hata değil, plan sınırı).</summary>
    public const string PlandaKapaliMetni = "Finnhub ücretsiz planında kapalı";

    private static readonly JsonSerializerOptions JsonAyarlari = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _http;
    private readonly string? _anahtar;
    private readonly TimeProvider _zaman;
    private readonly TimeSpan _zamanAsimi;
    private readonly Uri _temelAdres;
    private readonly DakikalikHizSinirlayici _sinirlayici;
    private readonly object _kilit = new();
    private readonly KapaliUcKaydi _kapaliUclar;

    // "uç|sembol" → başarılı sonuç ve alındığı an.
    private readonly Dictionary<string, (object Veri, DateTime Zaman)> _onbellek = new(StringComparer.OrdinalIgnoreCase);

    // Uç → 401 (anahtar geçersiz) cevabı ve alındığı an; 30 dk yeniden denenmez. 403 ise _kapaliUclar'da (kalıcı).
    private readonly Dictionary<string, (string Hata, DateTime Zaman)> _anahtarGecersiz = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="anahtar">Finnhub anahtarı; null/boşsa hiç istek atılmaz, her uç "anahtar tanımlı değil" olur.</param>
    /// <param name="dakikadaEnFazlaIstek">
    /// Bu sınıfın kendi sınırı (varsayılan <see cref="VarsayilanDakikalikSinir"/>). Fiyat sağlayıcısı da aynı anahtarı
    /// kullandığı için (ücretsiz plan ~60/dk) payı ona da bırakılır; hesap için bkz. VarsayilanDakikalikSinir.
    /// </param>
    /// <param name="kapaliUclar">Planda kapalı uçların kaydı; verilmezse yalnızca bellekte (uygulama VeritabaniKapaliUcKaydi verir).</param>
    public FinnhubSirketVerisiKaynagi(HttpClient http, string? anahtar, TimeProvider? zaman = null,
        TimeSpan? zamanAsimi = null, int dakikadaEnFazlaIstek = VarsayilanDakikalikSinir, Uri? temelAdres = null,
        KapaliUcKaydi? kapaliUclar = null)
    {
        _http = http;
        _anahtar = string.IsNullOrWhiteSpace(anahtar) ? null : anahtar.Trim();
        _zaman = zaman ?? TimeProvider.System;
        _zamanAsimi = zamanAsimi ?? TimeSpan.FromSeconds(10);
        _temelAdres = temelAdres ?? FinnhubFiyatSaglayici.VarsayilanAdres;
        _sinirlayici = new DakikalikHizSinirlayici(dakikadaEnFazlaIstek);
        _kapaliUclar = kapaliUclar ?? new BellekKapaliUcKaydi();
    }

    public async Task<SirketVerisi> GetirAsync(Varlik varlik, CancellationToken iptal = default)
    {
        string sembol = varlik.Sembol;
        if (varlik.Piyasa != Piyasa.ABD)
            return SirketVerisi.Desteklenmeyen(sembol);

        DateTime simdi = _zaman.GetUtcNow().UtcDateTime;
        string s = Uri.EscapeDataString(sembol);
        string bugun = simdi.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string baslangic = simdi.AddDays(-HaberGunSayisi).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // Uçlar sırayla çağrılır (aynı anda dört istek yerine); hız sınırı böylece öngörülebilir.
        var haberler = await UcGetirAsync<IReadOnlyList<HaberBasligi>>("haber", sembol,
            $"company-news?symbol={s}&from={baslangic}&to={bugun}", govde => HaberleriCozumle(sembol, govde), iptal);
        var analist = await UcGetirAsync<AnalistGorunumu>("analist", sembol,
            $"stock/recommendation?symbol={s}", AnalistiCozumle, iptal);
        var temel = await UcGetirAsync<TemelVeriler>("temel", sembol,
            $"stock/metric?symbol={s}&metric=all", govde => TemeliCozumle(govde, simdi), iptal);

        var hedef = await UcGetirAsync<FiyatHedefi>("hedef", sembol,
            $"stock/price-target?symbol={s}", FiyatHedefiniCozumle, iptal);

        return new SirketVerisi(sembol, true, haberler, analist, temel, hedef);
    }

    /// <summary>Yalnızca analist ucu (önbellek ve hız sınırı GetirAsync ile ortak). BIST/dövizde istek atılmaz.</summary>
    public Task<UcSonucu<AnalistGorunumu>> AnalistGetirAsync(Varlik varlik, CancellationToken iptal = default) =>
        varlik.Piyasa != Piyasa.ABD
            ? Task.FromResult(UcSonucu<AnalistGorunumu>.Alinamadi(SirketVerisi.DesteklenmiyorNedeni))
            : UcGetirAsync<AnalistGorunumu>("analist", varlik.Sembol,
                $"stock/recommendation?symbol={Uri.EscapeDataString(varlik.Sembol)}", AnalistiCozumle, iptal);

    /// <summary>
    /// Tek bir ucu getirir: önbellek → hız sınırı → istek → çözümleme. Hata fırlatmaz (iptal hariç);
    /// generic olduğu için üç uç aynı kuralları paylaşır.
    /// </summary>
    /// <param name="cozumle">Yanıt gövdesini veriye çevirir; veri yoksa nedenini <see cref="VeriYokException"/> ile bildirir.</param>
    private async Task<UcSonucu<T>> UcGetirAsync<T>(string uc, string sembol, string yol, Func<string, T> cozumle, CancellationToken iptal)
        where T : class
    {
        if (_anahtar is null)
            return UcSonucu<T>.Alinamadi($"{FinnhubFiyatSaglayici.AnahtarOrtamDegiskeni} tanımlı değil");

        string anahtar = $"{uc}|{sembol}";
        DateTime simdi = _zaman.GetUtcNow().UtcDateTime;
        lock (_kilit)
        {
            if (_onbellek.TryGetValue(anahtar, out var kayit) && simdi - kayit.Zaman < OnbellekSuresi)
                return UcSonucu<T>.Tamam((T)kayit.Veri);

            if (_anahtarGecersiz.TryGetValue(uc, out var yasak) && simdi - yasak.Zaman < OnbellekSuresi)
                return UcSonucu<T>.Alinamadi(yasak.Hata);
        }

        // Planda kapalı uç (kalıcı kayıt): istek atılmaz, hız sınırından da pay harcanmaz.
        string ucYolu = yol.Split('?')[0];
        if (_kapaliUclar.KapaliMi(Kaynak, ucYolu, _anahtar, simdi))
            return UcSonucu<T>.Kapali(PlandaKapaliMetni);

        lock (_kilit)
        {
            if (!_sinirlayici.IzinAl(simdi, out var bekleme))
                return UcSonucu<T>.Alinamadi($"Finnhub istek sınırı doldu, {Math.Ceiling(bekleme.TotalSeconds):0} sn sonra tekrar denenebilir");
        }

        try
        {
            string govde = await GetirAsync(yol, simdi, iptal);
            T veri = cozumle(govde);
            lock (_kilit)
                _onbellek[anahtar] = (veri, simdi);
            _kapaliUclar.AcikIsaretle(Kaynak, ucYolu);   // süre dolup yeniden denendiyse ve açıldıysa kayıt silinir
            return UcSonucu<T>.Tamam(veri);
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested)
        {
            throw;   // kullanıcı vazgeçti: sessizce yutulmaz
        }
        catch (VeriYokException ex) when (ex.HttpKodu == 403)
        {
            _kapaliUclar.KapaliIsaretle(Kaynak, ucYolu, _anahtar, 403, simdi);
            return UcSonucu<T>.Kapali(PlandaKapaliMetni);
        }
        catch (VeriYokException ex) when (ex.HttpKodu == 401)
        {
            lock (_kilit)
                _anahtarGecersiz[uc] = (ex.Message, simdi);
            return UcSonucu<T>.Alinamadi(ex.Message);
        }
        catch (VeriYokException ex)
        {
            return UcSonucu<T>.Alinamadi(ex.Message);
        }
        catch (JsonException)
        {
            return UcSonucu<T>.Alinamadi("Finnhub yanıtı geçerli JSON değil");
        }
        catch (Exception ex)
        {
            return UcSonucu<T>.Alinamadi(Maskele(ex.Message));
        }
    }

    private async Task<string> GetirAsync(string yol, DateTime simdi, CancellationToken iptal)
    {
        using var istek = new HttpRequestMessage(HttpMethod.Get, new Uri(_temelAdres, yol));
        istek.Headers.Add("X-Finnhub-Token", _anahtar);

        using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal);
        sure.CancelAfter(_zamanAsimi);
        try
        {
            using var yanit = await _http.SendAsync(istek, sure.Token);

            if (yanit.StatusCode == HttpStatusCode.TooManyRequests)
            {
                lock (_kilit)
                    _sinirlayici.SunucuDurdurdu(simdi, HizSiniriBeklemesi);
                throw new VeriYokException("Finnhub HTTP 429 (istek sınırı aşıldı)");
            }
            if (yanit.StatusCode == HttpStatusCode.Unauthorized)
                throw new VeriYokException("Finnhub HTTP 401 (anahtar geçersiz)", httpKodu: 401);
            if (yanit.StatusCode == HttpStatusCode.Forbidden)
                throw new VeriYokException("Finnhub HTTP 403 (bu uç planda kapalı)", httpKodu: 403);
            if (!yanit.IsSuccessStatusCode)
                throw new VeriYokException($"Finnhub HTTP {(int)yanit.StatusCode} döndürdü");

            return await yanit.Content.ReadAsStringAsync(sure.Token);
        }
        catch (OperationCanceledException) when (!iptal.IsCancellationRequested)
        {
            throw new VeriYokException($"Finnhub {_zamanAsimi.TotalSeconds:0.#} sn içinde yanıt vermedi");
        }
        catch (HttpRequestException ex)
        {
            throw new VeriYokException($"Finnhub bağlantı hatası: {Maskele(ex.Message)}");
        }
    }

    // ================= Yanıt çözümleme =================

    /// <summary>
    /// Örnek: [{"category":"company","datetime":1764600000,"headline":"...","source":"Reuters","url":"https://..."}, ...]
    /// Boş dizi geçerli bir cevaptır: "son 7 günde haber yok".
    /// </summary>
    private static IReadOnlyList<HaberBasligi> HaberleriCozumle(string sembol, string govde)
    {
        var liste = JsonSerializer.Deserialize<List<HaberYaniti>>(govde, JsonAyarlari) ?? [];
        return liste
            .Where(h => !string.IsNullOrWhiteSpace(h.Headline) && h.Datetime > 0)
            .OrderByDescending(h => h.Datetime)
            .DistinctBy(h => h.Headline!.Trim())
            .Take(EnFazlaHaber)
            .Select(h => new HaberBasligi(sembol, h.Headline!.Trim(),
                string.IsNullOrWhiteSpace(h.Source) ? Kaynak : h.Source.Trim(),
                DateTimeOffset.FromUnixTimeSeconds(h.Datetime).UtcDateTime,
                h.Url))
            .ToList();
    }

    /// <summary>Örnek: [{"buy":24,"hold":7,"period":"2026-11-01","sell":0,"strongBuy":13,"strongSell":0,"symbol":"AAPL"}, ...]</summary>
    private static AnalistGorunumu AnalistiCozumle(string govde)
    {
        var liste = JsonSerializer.Deserialize<List<TavsiyeYaniti>>(govde, JsonAyarlari) ?? [];
        var son = liste
            .Select(t => (t, Donem: DateOnly.TryParseExact(t.Period, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateOnly?)null))
            .Where(x => x.Donem is not null)
            .OrderByDescending(x => x.Donem)
            .FirstOrDefault();
        if (son.t is null)
            throw new VeriYokException("Finnhub bu sembol için analist verisi döndürmedi");

        var t = son.t;
        return new AnalistGorunumu(son.Donem!.Value, t.StrongBuy, t.Buy, t.Hold, t.Sell, t.StrongSell, Kaynak);
    }

    /// <summary>
    /// Örnek: {"metric":{"52WeekHigh":288.6,"52WeekHighDate":"2026-10-30","52WeekLow":169.2,"52WeekLowDate":"2026-04-08","peTTM":35.1},...}
    /// F/K alanının adı planlara göre değişebildiği için birkaç ad sırayla denenir.
    /// </summary>
    private static TemelVeriler TemeliCozumle(string govde, DateTime simdi)
    {
        using var belge = JsonDocument.Parse(govde);
        if (!belge.RootElement.TryGetProperty("metric", out var m) || m.ValueKind != JsonValueKind.Object || !m.EnumerateObject().Any())
            throw new VeriYokException("Finnhub bu sembol için temel veri döndürmedi");

        decimal? fk = new[] { "peTTM", "peExclExtraTTM", "peBasicExclExtraTTM", "peNormalizedAnnual" }
            .Select(ad => Sayi(m, ad))
            .FirstOrDefault(d => d is not null);

        var veri = new TemelVeriler(fk, Sayi(m, "52WeekHigh"), Tarih(m, "52WeekHighDate"),
            Sayi(m, "52WeekLow"), Tarih(m, "52WeekLowDate"), simdi, Kaynak);
        if (veri is { FiyatKazancOrani: null, Yuksek52Hafta: null, Dusuk52Hafta: null })
            throw new VeriYokException("Finnhub yanıtında F/K ve 52 haftalık aralık yok");
        return veri;
    }

    /// <summary>
    /// Örnek: {"lastUpdated":"2026-11-28 00:00:00","symbol":"AAPL","targetHigh":420,"targetLow":250,"targetMean":372.5,"targetMedian":375}
    /// Ortalama hedef yoksa ya da sıfırsa veri yok sayılır.
    /// </summary>
    private static FiyatHedefi FiyatHedefiniCozumle(string govde)
    {
        using var belge = JsonDocument.Parse(govde);
        var k = belge.RootElement;
        if (k.ValueKind != JsonValueKind.Object || Sayi(k, "targetMean") is not { } ortalama || ortalama <= 0)
            throw new VeriYokException("Finnhub bu sembol için fiyat hedefi döndürmedi");

        DateOnly? tarih = k.TryGetProperty("lastUpdated", out var t) && t.ValueKind == JsonValueKind.String
                          && t.GetString() is { Length: >= 10 } metin
                          && DateOnly.TryParseExact(metin[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : null;
        return new FiyatHedefi(ortalama, Sayi(k, "targetMedian"), Sayi(k, "targetHigh"), Sayi(k, "targetLow"), tarih, Kaynak);
    }

    private static decimal? Sayi(JsonElement m, string ad) =>
        m.TryGetProperty(ad, out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetDecimal(out var d) ? Math.Round(d, 2) : null;

    private static DateOnly? Tarih(JsonElement m, string ad) =>
        m.TryGetProperty(ad, out var e) && e.ValueKind == JsonValueKind.String
        && DateOnly.TryParseExact(e.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : null;

    private string Maskele(string metin) => _anahtar is null ? metin : metin.Replace(_anahtar, "***");

    private sealed record HaberYaniti(string? Headline, string? Source, long Datetime, string? Url);

    private sealed record TavsiyeYaniti(string? Period, int StrongBuy, int Buy, int Hold, int Sell, int StrongSell);

    /// <summary>Bir ucun verisi alınamadı; mesaj kullanıcıya/asistana gösterilecek neden. Sınıf dışına çıkmaz.</summary>
    private sealed class VeriYokException(string neden, int? httpKodu = null) : Exception(neden)
    {
        /// <summary>401: anahtar geçersiz; 403: uç planda kapalı. Diğer hatalarda null.</summary>
        public int? HttpKodu { get; } = httpKodu;
    }
}
