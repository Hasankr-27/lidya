using System.Net;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Gecmis;

/// <summary>
/// HTTP ile çalışan geçmiş kaynaklarının ortak tabanı (soyut sınıf): istekler SIRAYLA atılır ve aralarında
/// <see cref="IstekAraligi"/> kadar beklenir; böylece TCMB ve Finnhub sunucuları yorulmaz, hız sınırına takılmayız.
/// Tek bir isteğin sonucu <see cref="IstekSonucu"/> ile döner; hata exception yerine sonuç olarak gelir ki
/// alt sınıflar her durumu (404 = o gün yok, 403 = erişim yok...) kolayca ayırsın.
/// </summary>
public abstract class AralikliGecmisKaynagi : IGecmisFiyatKaynagi
{
    private bool _ilkIstek = true;

    protected HttpClient Http { get; }
    public TimeSpan IstekAraligi { get; }
    protected TimeSpan ZamanAsimi { get; }

    public abstract string Ad { get; }

    protected AralikliGecmisKaynagi(HttpClient http, TimeSpan istekAraligi, TimeSpan? zamanAsimi = null)
    {
        Http = http;
        IstekAraligi = istekAraligi;
        ZamanAsimi = zamanAsimi ?? TimeSpan.FromSeconds(15);
    }

    public abstract bool Destekler(Varlik varlik);

    public abstract Task<IReadOnlyList<FiyatKaydi>> GetirAsync(IReadOnlyList<EksikGunler> istekler,
        ICollection<string> gunluk, CancellationToken iptal = default);

    /// <summary>Bir HTTP isteğinin sonucu: durum kodu ve gövde, ya da ağ/zaman aşımı hatasının açıklaması.</summary>
    protected sealed record IstekSonucu(HttpStatusCode? Kod, string? Govde, string? Hata)
    {
        public bool Basarili => Kod is { } k && (int)k is >= 200 and < 300 && Govde is not null;
    }

    /// <summary>
    /// İsteği atar; ilk istek hariç önce <see cref="IstekAraligi"/> kadar bekler. Ağ hatası ve zaman aşımı
    /// exception değil <see cref="IstekSonucu.Hata"/> olarak döner. Uygulama kapanırken (iptal) OperationCanceledException fırlar.
    /// </summary>
    protected async Task<IstekSonucu> SiraylaGetirAsync(HttpRequestMessage istek, CancellationToken iptal)
    {
        if (!_ilkIstek && IstekAraligi > TimeSpan.Zero)
            await Task.Delay(IstekAraligi, iptal);
        _ilkIstek = false;

        using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal);
        sure.CancelAfter(ZamanAsimi);
        try
        {
            using var yanit = await Http.SendAsync(istek, sure.Token);
            string govde = await yanit.Content.ReadAsStringAsync(sure.Token);
            return new IstekSonucu(yanit.StatusCode, govde, null);
        }
        catch (OperationCanceledException) when (!iptal.IsCancellationRequested)
        {
            return new IstekSonucu(null, null, $"{ZamanAsimi.TotalSeconds:0} sn içinde yanıt gelmedi");
        }
        catch (HttpRequestException ex)
        {
            return new IstekSonucu(null, null, $"bağlantı hatası: {ex.Message}");
        }
    }
}
