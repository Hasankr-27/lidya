using System.Globalization;
using System.Text.RegularExpressions;
using Lidya.Business.Servisler;
using Lidya.Domain.Emirler;
using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;

namespace Lidya.Business.YapayZeka;

/// <summary>İptal taslağı hazırlanırken gereken veriler: aktif simülasyon ve onun emirleri (okuma; değiştirme yok).</summary>
public sealed record IptalOrtami(int HesapId, IReadOnlyList<Emir> Emirler)
{
    public static IptalOrtami Olustur(EmirServisi emirler, int hesapId) => new(hesapId, emirler.HesabinEmirleri(hesapId));
}

/// <summary>İptal kartında listelenen tek bir bekleyen emir. Metin koddan yazılır.</summary>
/// <param name="Aciklama">Ör. "No 12 · THYAO · limit alış · 10 adet @ 280,00 TRY".</param>
public sealed record IptalAdayi(int EmirId, string Sembol, EmirYonu Yon, string Aciklama);

/// <summary>
/// Asistanın hazırladığı iptal TASLAĞI. Hiçbir emir iptal edilmiş değildir: kullanıcı karttaki "İptal et" düğmesine
/// basınca <see cref="Uygula"/> çağrılır. Taslak hazırlandığı simülasyona bağlıdır; başka simülasyonda uygulanamaz.
/// </summary>
/// <param name="HesapId">Taslağın hazırlandığı simülasyon; simülasyon açık değilse null.</param>
/// <param name="Emirler">İptal edilecek bekleyen emirler; boşsa <see cref="Metin"/> yalnızca bilgi/açıklamadır.</param>
public sealed record EmirIptalTaslagi(int? HesapId, IReadOnlyList<IptalAdayi> Emirler, string Metin)
{
    public const string BaskaSimulasyonMesaji =
        "Bu iptal kartı başka bir simülasyonda hazırlandı; bu simülasyonda kullanılamaz. İsteği yeniden yazın.";

    public bool OnayBekliyor => Emirler.Count > 0;

    /// <summary>
    /// Kullanıcı "İptal et"e bastı: önce taslağın açık simülasyona ait olduğu doğrulanır, sonra emirler
    /// EmirServisi'nde iptal edilir (yalnızca o simülasyonun bekleyen emirleri; bkz. KullaniciIptaliYap).
    /// </summary>
    /// <exception cref="GecersizEmirException">Taslak başka bir simülasyona ait ya da iptal edilecek emir yok.</exception>
    public IReadOnlyList<EmirIptalSonucu> Uygula(EmirServisi emirler, int aktifHesapId)
    {
        Dogrula(aktifHesapId);
        return emirler.KullaniciIptaliYap(HesapId!.Value, Emirler.Select(e => e.EmirId));
    }

    /// <summary>Taslak açık simülasyonda uygulanabilir mi? Uygulanamıyorsa GecersizEmirException.</summary>
    public void Dogrula(int aktifHesapId)
    {
        if (!OnayBekliyor)
            throw new GecersizEmirException("İptal edilecek bir emir yok.");
        if (HesapId != aktifHesapId)
            throw new GecersizEmirException(BaskaSimulasyonMesaji);
    }

    /// <summary>Kartın sonuç satırı, ör. "✓ 2 emir iptal edildi (No 12, No 13)." + iptal edilemeyenlerin nedenleri.</summary>
    public static string SonucMetni(IReadOnlyList<EmirIptalSonucu> sonuclar)
    {
        var parcalar = new List<string>();
        var edilenler = sonuclar.Where(s => s.IptalEdildi).ToList();
        if (edilenler.Count > 0)
            parcalar.Add($"✓ {edilenler.Count} emir iptal edildi ({string.Join(", ", edilenler.Select(s => $"No {s.EmirId}"))}). " +
                         "Kayıtlar Emirler sekmesinde \"İptal edildi\" olarak duruyor.");
        parcalar.AddRange(sonuclar.Where(s => !s.IptalEdildi).Select(s => s.Neden!));
        return parcalar.Count == 0 ? "İptal edilecek emir kalmadı." : string.Join(" ", parcalar);
    }
}

/// <summary>
/// "THYAO emrimi iptal et", "bekleyen emirlerimi iptal et" gibi isteklerden iptal taslağı hazırlar.
/// Asistan emri KENDİSİ İPTAL ETMEZ: yalnızca eşleşen bekleyen emirleri bulur ve listeler; iptal kullanıcının
/// karttaki "İptal et" düğmesiyle olur. Eşleştirme kurallıdır (model gerekmez, sonuç her zaman aynıdır):
///   - Mesajda sembol varsa ("THYAO", "dolar") yalnızca o varlıkların emirleri, yoksa tüm bekleyen emirler.
///   - "alış" / "satış" geçiyorsa yalnızca o yöndeki emirler.
///   - Yalnızca "Bekliyor" durumundaki emirler listelenir. Eşleşen bekleyen emir yoksa nedeni söylenir
///     (ör. "son THYAO emrin gerçekleşmiş; gerçekleşmiş emir iptal edilemez").
/// </summary>
public sealed partial class EmirIptalServisi
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Bu cevapların kaynağı: model değil, kod.</summary>
    public const string Kaynak = "Lidya";

    private readonly Func<CancellationToken, Task<IptalOrtami?>> _ortamKaynagi;

    /// <param name="ortamKaynagi">Aktif simülasyonun emirleri; simülasyon açık değilse null.</param>
    public EmirIptalServisi(Func<CancellationToken, Task<IptalOrtami?>> ortamKaynagi) => _ortamKaynagi = ortamKaynagi;

    /// <summary>İptal taslağını hazırlar. Hiçbir emri değiştirmez. İstisna fırlatmaz (iptal hariç).</summary>
    public async Task<EmirIptalTaslagi> TaslakHazirlaAsync(string mesaj, CancellationToken iptal = default)
    {
        try
        {
            var ortam = await _ortamKaynagi(iptal);
            return ortam is null
                ? new EmirIptalTaslagi(null, [], "Emir iptali için önce bir simülasyon açık olmalı.")
                : Hazirla(mesaj, ortam);
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new EmirIptalTaslagi(null, [],
                $"Bekleyen emirlerine şu an ulaşamadım ({ex.Message}). Emirler sekmesinde emre sağ tıklayıp \"Emri iptal et\" diyebilirsin.");
        }
    }

    /// <summary>Mesaja uyan bekleyen emirleri bulur ve kart metnini yazar (saf fonksiyon: veritabanına dokunmaz).</summary>
    public static EmirIptalTaslagi Hazirla(string mesaj, IptalOrtami ortam)
    {
        // Güvenlik: başka simülasyonun emri ortamda olsa bile listelenmez.
        var emirler = ortam.Emirler.Where(e => e.HesapId == ortam.HesapId).ToList();
        var semboller = NiyetSiniflandirici.SembolleriBul(mesaj);
        EmirYonu? yon = YonBul(mesaj);

        bool Uyar(Emir e) => (semboller.Count == 0 || semboller.Contains(e.Varlik.Sembol)) && (yon is null || e.Yon == yon);

        var adaylar = emirler.Where(e => e.Durum == EmirDurumu.Bekliyor && Uyar(e))
            .OrderBy(e => e.Id)
            .Select(e => new IptalAdayi(e.Id, e.Varlik.Sembol, e.Yon, Aciklama(e)))
            .ToList();

        if (adaylar.Count > 0)
        {
            string ne = adaylar.Count == 1 ? "Bu bekleyen emir isteğine uyuyor" : $"Bu {adaylar.Count} bekleyen emir isteğine uyuyor";
            return new EmirIptalTaslagi(ortam.HesapId, adaylar,
                $"{ne}. Emri ben iptal etmedim; iptal etmek için aşağıdaki \"İptal et\" düğmesine bas.");
        }

        return new EmirIptalTaslagi(ortam.HesapId, [], BulunamadiMetni(emirler, semboller, yon));
    }

    /// <summary>Eşleşen bekleyen emir yoksa nedenini söyleyen metin.</summary>
    private static string BulunamadiMetni(List<Emir> emirler, IReadOnlyList<string> semboller, EmirYonu? yon)
    {
        var bekleyenler = emirler.Where(e => e.Durum == EmirDurumu.Bekliyor).ToList();
        if (bekleyenler.Count == 0 && semboller.Count == 0)
            return "Bu simülasyonda bekleyen emrin yok; iptal edilecek emir bulunamadı.";

        string kim = string.Join(", ", semboller) + (yon is null ? "" : yon == EmirYonu.Al ? " alış" : " satış");
        var parcalar = new List<string> { $"{(semboller.Count == 0 ? "Bu isteğe uyan" : kim + " için")} bekleyen emrin yok." };

        // Son emri sonuçlanmışsa (gerçekleşmiş / iptal edilmiş) nedeni anlaşılır biçimde söylenir.
        var son = emirler.Where(e => (semboller.Count == 0 || semboller.Contains(e.Varlik.Sembol)) && (yon is null || e.Yon == yon))
            .MaxBy(e => e.Id);
        if (son is not null)
            parcalar.Add(son.Durum == EmirDurumu.Gerceklesti
                ? $"Son {son.Varlik.Sembol} emrin (No {son.Id}) gerçekleşmiş; gerçekleşmiş emir iptal edilemez."
                : $"Son {son.Varlik.Sembol} emrin (No {son.Id}) zaten iptal edilmiş.");

        if (bekleyenler.Count > 0)
            parcalar.Add("Bekleyen emirlerin: " + string.Join(", ", bekleyenler.Select(e => $"No {e.Id} {e.Varlik.Sembol}")) + ".");
        return string.Join(" ", parcalar);
    }

    /// <summary>"No 12 · THYAO · limit alış · 10 adet @ 280,00 TRY"</summary>
    public static string Aciklama(Emir e)
    {
        string tur = e switch { LimitEmri => "limit", StopEmri => "stop", _ => "piyasa" };
        string yon = e.Yon == EmirYonu.Al ? "alış" : "satış";
        string adet = e.Adet.ToString("#,0.####", Tr);
        string fiyat = e.BelirlenenFiyat is { } f
            ? $" @ {f.ToString(e.Varlik.Tur == VarlikTuru.Doviz ? "N4" : "N2", Tr)} {e.Varlik.ParaBirimi}"
            : "";
        return $"No {e.Id} · {e.Varlik.Sembol} · {tur} {yon} · {adet} adet{fiyat}";
    }

    private static EmirYonu? YonBul(string mesaj)
    {
        string kucuk = mesaj.ToLower(Tr);
        bool alis = AlisIfadesi().IsMatch(kucuk), satis = SatisIfadesi().IsMatch(kucuk);
        return alis == satis ? null : alis ? EmirYonu.Al : EmirYonu.Sat;
    }

    [GeneratedRegex(@"\bal[ıi][şs]", RegexOptions.CultureInvariant)]
    private static partial Regex AlisIfadesi();

    [GeneratedRegex(@"\bsat[ıi][şs]", RegexOptions.CultureInvariant)]
    private static partial Regex SatisIfadesi();
}
