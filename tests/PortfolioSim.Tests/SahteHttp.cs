using System.Net;
using System.Text;

namespace PortfolioSim.Tests;

/// <summary>
/// Gerçek ağa çıkmayan sahte HttpMessageHandler. Her isteği kaydeder ve verilen fonksiyonla yanıtlar.
/// Böylece testler gerçek API'ye hiç istek atmaz.
/// </summary>
public class SahteHttpIsleyici : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _yanitla;

    public List<Uri> Istekler { get; } = new();

    public SahteHttpIsleyici(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> yanitla)
    {
        _yanitla = yanitla;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage istek, CancellationToken iptal)
    {
        Istekler.Add(istek.RequestUri!);
        return _yanitla(istek, iptal);
    }

    /// <summary>Bir sahte işleyicinin yanıtını başka bir sahte işleyici içinden kullanmak için.</summary>
    public Task<HttpResponseMessage> GonderAsync(HttpRequestMessage istek, CancellationToken iptal) => SendAsync(istek, iptal);

    /// <summary>Frankfurter'in /v2/providers/tcmb/rate/{birim}/try ucunu taklit eder.</summary>
    public static SahteHttpIsleyici BasariliFrankfurter(string tarih = "2026-11-27") => new((istek, _) =>
    {
        // Adresin sondan ikinci parçası para birimi: .../rate/usd/try
        string birim = istek.RequestUri!.Segments[^2].TrimEnd('/').ToUpperInvariant();
        decimal kur = OrnekKurlar[birim];
        string json = $$"""{"date":"{{tarih}}","base":"{{birim}}","quote":"TRY","rate":{{kur.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}""";
        return Task.FromResult(Json(json));
    });

    /// <summary>Gerçek bir günden alınmış örnek TCMB kurları (1 birimin TL karşılığı).</summary>
    public static readonly Dictionary<string, decimal> OrnekKurlar = new()
    {
        ["USD"] = 50.63215m, ["EUR"] = 55.5458m, ["GBP"] = 66.3571m, ["CHF"] = 60.7684m, ["JPY"] = 0.3179915m,
    };

    public static HttpResponseMessage Json(string govde, HttpStatusCode kod = HttpStatusCode.OK) =>
        new(kod) { Content = new StringContent(govde, Encoding.UTF8, "application/json") };
}

/// <summary>Testlerde "şimdi"yi elle belirlemek için.</summary>
public class SabitZaman : TimeProvider
{
    public DateTimeOffset Simdi { get; set; }

    public SabitZaman(DateTimeOffset simdi)
    {
        Simdi = simdi;
    }

    public override DateTimeOffset GetUtcNow() => Simdi;
}
