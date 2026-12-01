using System.Text.Json;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Business.Kur;

/// <summary>
/// ALTERNATİF kur servisi: Frankfurter API'sinden (api.frankfurter.dev, ücretsiz, anahtar istemez) TCMB'nin
/// günlük referans kurlarını çeker. Varsayılan servis artık TcmbKurServisi'dir (doğrudan TCMB'den);
/// bu sınıf aynı soyut atadan (GunlukKurServisiTemel) türediği için istenirse onun yerine takılabilir.
///
/// ÖNEMLİ: Bunlar ANLIK piyasa fiyatı değil, GÜNLÜK referans kurlarıdır. Bu yüzden günde bir kez çekmek yeterlidir:
/// sonuç bellekte ve (verilirse) veritabanında saklanır, aynı gün (UTC) içinde tekrar istek atılmaz.
/// Hata (ağ, zaman aşımı, 500, bozuk JSON) olursa son başarılı kur kullanılır, o da yoksa KurBulunamadiException.
/// </summary>
public class FrankfurterKurServisi : GunlukKurServisiTemel
{
    public const string Ad = "Frankfurter/TCMB";
    public static readonly Uri VarsayilanAdres = new("https://api.frankfurter.dev/");

    private static readonly JsonSerializerOptions JsonAyarlari = new() { PropertyNameCaseInsensitive = true };

    private readonly Uri _temelAdres;

    public override string KaynakAdi => Ad;

    /// <param name="http">İstekleri gönderen istemci. Testlerde sahte bir HttpMessageHandler ile kurulur.</param>
    /// <param name="onbellek">Verilmezse sadece bellekte saklanır.</param>
    /// <param name="zaman">"Bugün" nedir? Testlerde sabit zaman verilir.</param>
    /// <param name="zamanAsimi">Tek bir isteğin en fazla bekleme süresi (varsayılan 10 sn).</param>
    public FrankfurterKurServisi(HttpClient http, IKurOnbellegi? onbellek = null, TimeProvider? zaman = null,
        Uri? temelAdres = null, TimeSpan? zamanAsimi = null)
        : base(http, onbellek, zaman, zamanAsimi)
    {
        _temelAdres = temelAdres ?? VarsayilanAdres;
    }

    /// <summary>Günlük kur: aynı UTC gününde çekildiyse tazedir.</summary>
    protected override bool TazeMi(DateTime cekilmeZamani, DateTime simdi) =>
        DateOnly.FromDateTime(cekilmeZamani) == DateOnly.FromDateTime(simdi);

    protected override async Task<GunlukKurlar> KaynaktanCekAsync(CancellationToken iptal)
    {
        var kurlar = new Dictionary<ParaBirimi, decimal>();
        DateOnly kurTarihi = default;

        // Her para birimi için tek bir küçük istek: GET /v2/providers/tcmb/rate/usd/try
        // Yanıt: {"date":"2026-11-27","base":"USD","quote":"TRY","rate":50.63215}
        foreach (var birim in DesteklenenBirimler)
        {
            var adres = new Uri(_temelAdres, $"v2/providers/tcmb/rate/{birim.ToString().ToLowerInvariant()}/try");
            var (kur, tarih) = YanitiCozumle(birim, await MetinGetirAsync(adres, iptal));
            kurlar[birim] = kur;
            if (tarih > kurTarihi)
                kurTarihi = tarih;
        }

        return new GunlukKurlar(kurTarihi, Zaman.GetUtcNow().UtcDateTime, KaynakAdi, kurlar);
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

    /// <summary>Frankfurter'in tek kur yanıtı.</summary>
    private record KurYaniti(string? Date, string? Base, string? Quote, decimal Rate);
}
