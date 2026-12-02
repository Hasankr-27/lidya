using System.Net;
using System.Text.Json;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Gecmis;

/// <summary>
/// ABD hisselerinin geçmişi: Finnhub günlük mum verisi.
/// GET https://finnhub.io/api/v1/stock/candle?symbol=AAPL&amp;resolution=D&amp;from=UNIX&amp;to=UNIX
/// Yanıt: {"s":"ok","t":[unix...],"c":[kapanış...],...} veya {"s":"no_data"}.
///
/// Mum verisi Finnhub'ın ücretsiz katmanında kapalıdır (HTTP 403). O durumda hata VERİLMEZ: günlüğe bir satır yazılır,
/// ABD geçmişi atlanır ve uç KapaliUcKaydi'na yazılır; sonraki açılışlarda (7 gün boyunca) hiç istek atılmaz.
/// Anahtar yoksa hiç istek atılmaz.
/// Anahtar adrese değil "X-Finnhub-Token" başlığına konur (bkz. FinnhubFiyatSaglayici).
/// </summary>
public class FinnhubGecmisKaynagi : AralikliGecmisKaynagi
{
    private static readonly JsonSerializerOptions JsonAyarlari = new() { PropertyNameCaseInsensitive = true };

    private readonly string? _anahtar;
    private readonly Uri _temelAdres;
    private readonly KapaliUcKaydi _kapaliUclar;

    /// <summary>Kapalı uç kaydındaki adı.</summary>
    public const string MumUcu = "stock/candle";

    public override string Ad => FiyatKaynaklari.Finnhub;

    /// <param name="istekAraligi">İki istek arası bekleme (varsayılan 1,5 sn; ücretsiz plan dakikada ~60 istek).</param>
    /// <param name="kapaliUclar">Planda kapalı uçların kaydı; verilmezse yalnızca bellekte (uygulama veritabanını verir).</param>
    public FinnhubGecmisKaynagi(HttpClient http, string? anahtar, TimeSpan? istekAraligi = null, Uri? temelAdres = null,
        KapaliUcKaydi? kapaliUclar = null)
        : base(http, istekAraligi ?? TimeSpan.FromSeconds(1.5))
    {
        _anahtar = string.IsNullOrWhiteSpace(anahtar) ? null : anahtar.Trim();
        _temelAdres = temelAdres ?? FinnhubFiyatSaglayici.VarsayilanAdres;
        _kapaliUclar = kapaliUclar ?? new BellekKapaliUcKaydi();
    }

    public override bool Destekler(Varlik varlik) => varlik.Piyasa == Piyasa.ABD;

    public override async Task<IReadOnlyList<FiyatKaydi>> GetirAsync(IReadOnlyList<EksikGunler> istekler,
        ICollection<string> gunluk, CancellationToken iptal = default)
    {
        var kayitlar = new List<FiyatKaydi>();
        if (_anahtar is null)
        {
            gunluk.Add($"Finnhub: {FinnhubFiyatSaglayici.AnahtarOrtamDegiskeni} tanımlı değil, ABD geçmişi atlandı.");
            return kayitlar;
        }
        if (istekler.Count > 0 && _kapaliUclar.KapaliMi(FiyatKaynaklari.Finnhub, MumUcu, _anahtar, DateTime.UtcNow))
        {
            gunluk.Add("Finnhub: mum verisi ücretsiz planda kapalı (kayıtlı), ABD geçmişi istek atılmadan atlandı.");
            return kayitlar;
        }

        foreach (var (varlik, gunler) in istekler)
        {
            // Eksik günlerin ilkinden sonuncusuna kadar tek istek (sembol başına bir istek).
            long from = new DateTimeOffset(gunler.Min().ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).ToUnixTimeSeconds();
            long to = new DateTimeOffset(gunler.Max().ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero).ToUnixTimeSeconds();
            using var istek = new HttpRequestMessage(HttpMethod.Get,
                new Uri(_temelAdres, $"stock/candle?symbol={Uri.EscapeDataString(varlik.Sembol)}&resolution=D&from={from}&to={to}"));
            istek.Headers.Add("X-Finnhub-Token", _anahtar);

            var sonuc = await SiraylaGetirAsync(istek, iptal);

            if (sonuc.Kod is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                if (sonuc.Kod == HttpStatusCode.Forbidden)   // planda kapalı: kalıcı olarak hatırla
                    _kapaliUclar.KapaliIsaretle(FiyatKaynaklari.Finnhub, MumUcu, _anahtar, 403, DateTime.UtcNow);
                gunluk.Add($"Finnhub: mum verisine erişim yok (HTTP {(int)sonuc.Kod}; ücretsiz katmanda kapalı olabilir), ABD geçmişi atlandı.");
                return kayitlar;   // diğer semboller için de aynı cevap gelir; boşuna istek atma
            }
            if (sonuc.Kod == HttpStatusCode.TooManyRequests)
            {
                gunluk.Add("Finnhub: istek sınırı aşıldı (HTTP 429), kalan ABD geçmişi bir sonraki açılışa kaldı.");
                return kayitlar;
            }
            if (!sonuc.Basarili)
            {
                gunluk.Add($"Finnhub {varlik.Sembol}: alınamadı ({sonuc.Hata ?? $"HTTP {(int)sonuc.Kod!}"}), atlandı.");
                continue;
            }

            MumYaniti? mum;
            try
            {
                mum = JsonSerializer.Deserialize<MumYaniti>(sonuc.Govde!, JsonAyarlari);
            }
            catch (JsonException)
            {
                gunluk.Add($"Finnhub {varlik.Sembol}: yanıt geçerli JSON değil, atlandı.");
                continue;
            }

            if (mum is not { S: "ok", T: { } zamanlar, C: { } kapanislar } || zamanlar.Length != kapanislar.Length)
            {
                gunluk.Add($"Finnhub {varlik.Sembol}: bu aralıkta veri yok ({mum?.S ?? "boş yanıt"}), atlandı.");
                continue;
            }

            var istenen = gunler.ToHashSet();
            for (int i = 0; i < zamanlar.Length; i++)
            {
                var gun = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(zamanlar[i]).UtcDateTime);
                if (istenen.Remove(gun) && kapanislar[i] > 0)   // Remove: aynı gün iki kez gelirse bir kez yazılır
                    kayitlar.Add(new FiyatKaydi(varlik, kapanislar[i], FiyatKaynaklari.GunlukZaman(gun), FiyatKaydiTuru.Gunluk, Ad));
            }
        }

        return kayitlar;
    }

    /// <summary>Finnhub mum yanıtı: s = durum, t = gün başı (Unix sn), c = kapanış fiyatları.</summary>
    private sealed record MumYaniti(string? S, long[]? T, decimal[]? C);
}
