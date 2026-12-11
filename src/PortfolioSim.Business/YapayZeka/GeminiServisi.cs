using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PortfolioSim.Business.Gunluk;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Google Gemini API'sini HttpClient ile çağırır: POST {UcNokta}models/{Model}:generateContent
///
/// API anahtarı: GEMINI_API_KEY ortam değişkeninden okunur; koda ve repoya YAZILMAZ. Anahtar URL'ye değil
/// "x-goog-api-key" başlığına konur, böylece adres bir günlüğe düşse bile anahtar görünmez.
///
/// Yedeğe düşme: anahtar yoksa, ayar dosyası okunamadıysa, ağ hatası, kota aşımı (429), zaman aşımı (20 sn) veya
/// bozuk yanıt olursa uygulama ÇÖKMEZ; cevap SahteYapayZekaServisi'nden (çevrimdışı yedek) gelir. Nedeni türüyle
/// birlikte SonNeden'de tutulur (arayüz "429 kota", "zaman aşımı" gibi kısa sebebi gösterir), AktifKaynak
/// "Çevrimdışı yedek" olur. 429 sonrası 1 dakika Gemini'ye hiç istek atılmaz.
/// Her yedeğe düşüş ve Gemini'nin yeniden cevap vermesi uygulama günlüğüne (IUygulamaGunlugu) zaman damgasıyla yazılır.
/// Yalnızca kullanıcı isteği kendisi iptal ederse (pencere kapandı) OperationCanceledException yukarı iletilir.
/// </summary>
public class GeminiServisi : IYapayZekaServisi, IYapilandirilmisYanitServisi
{
    public const string Ad = "Gemini";
    public const string AnahtarOrtamDegiskeni = "GEMINI_API_KEY";

    /// <summary>Günlük satırlarında görünen kaynak adı.</summary>
    public const string GunlukKaynagi = "Asistan";

    /// <summary>Sunucu 429 döndürürse bu süre boyunca doğrudan yedek kullanılır.</summary>
    public static readonly TimeSpan KotaBeklemesi = TimeSpan.FromMinutes(1);

    /// <summary>Hata gövdesinden ayrıntıya eklenen mesajın en fazla uzunluğu.</summary>
    private const int EnUzunHataMesaji = 200;

    /// <summary>Düşük sıcaklık: açıklamalar tutarlı ve ölçülü olsun.</summary>
    private const double Sicaklik = 0.3;

    private static readonly JsonSerializerOptions JsonAyarlari = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>"Yeniden dene"de atılan kısa deneme isteği: az token harcar, cevabı kullanıcıya gösterilmez.</summary>
    private const string DenemeTalimati = "Bu bir bağlantı denemesidir.";
    private const string DenemeSorusu = "Yalnızca \"tamam\" yaz.";

    private readonly HttpClient _http;
    private readonly Func<string?>? _anahtarKaynagi;
    private string? _anahtar;
    private readonly GeminiAyarlari? _ayarlar;
    private readonly string? _ayarHatasi;
    private readonly IYapayZekaServisi _yedek;
    private readonly TimeProvider _zaman;
    private readonly IUygulamaGunlugu? _gunluk;
    private DateTimeOffset? _kotaBitis;

    /// <param name="anahtar">Gemini API anahtarı; null/boşsa her soru yedekten cevaplanır. Bkz. AnahtariOku.</param>
    /// <param name="ayarlar">Model, uç nokta, zaman aşımı; null ise her soru yedekten cevaplanır.</param>
    /// <param name="ayarHatasi">Ayarlar okunamadıysa nedeni (SonNeden'de gösterilir).</param>
    /// <param name="yedek">Gemini kullanılamayınca cevap veren servis; verilmezse SahteYapayZekaServisi.</param>
    /// <param name="gunluk">Yedeğe düşme nedenlerinin yazılacağı günlük; verilmezse günlük tutulmaz.</param>
    /// <param name="anahtarKaynagi">"Yeniden dene"de anahtarı tekrar okumak için (örn. AnahtariOku); verilmezse ilk anahtar kalır.</param>
    public GeminiServisi(HttpClient http, string? anahtar, GeminiAyarlari? ayarlar, IYapayZekaServisi? yedek = null,
        string? ayarHatasi = null, TimeProvider? zaman = null, IUygulamaGunlugu? gunluk = null, Func<string?>? anahtarKaynagi = null)
    {
        _http = http;
        _anahtarKaynagi = anahtarKaynagi;
        _anahtar = Temizle(anahtar);
        _ayarlar = ayarlar;
        _ayarHatasi = ayarHatasi;
        _yedek = yedek ?? new SahteYapayZekaServisi();
        _zaman = zaman ?? TimeProvider.System;
        _gunluk = gunluk;

        // Henüz soru sorulmadı: gösterge, ilk cevabın nereden gelmesinin beklendiğini söyler.
        AktifKaynak = Kullanilabilir ? Ad : _yedek.AktifKaynak;
        if (KullanilamamaNedeni() is { } neden)
            YedegeDus(neden, "Açılışta Gemini kullanılamıyor");
    }

    /// <summary>Anahtar ve ayarlar tamam mı? Değilse Gemini'ye hiç istek atılmaz.</summary>
    public bool Kullanilabilir => _anahtar is not null && _ayarlar is not null;

    public string AktifKaynak { get; private set; }

    /// <summary>Son sorunun neden yedekten cevaplandığı (tür, ayrıntı, zaman); Gemini cevap verdiyse null.</summary>
    public YedekNedeni? SonNeden { get; private set; }

    /// <summary>Son nedenin ayrıntılı metni; Gemini cevap verdiyse null.</summary>
    public string? SonHata => SonNeden?.Ayrinti;

    /// <summary>Kullanılan model adı (ayar yoksa null).</summary>
    public string? Model => _ayarlar?.Model;

    /// <summary>
    /// Anahtarı GEMINI_API_KEY ortam değişkeninden okur; tanımlı değilse null.
    /// Önce sürecin kendi ortamına, bulamazsa kullanıcı düzeyindeki değişkene bakar: "setx" ile tanımlanan değişken,
    /// ondan ÖNCE açılmış Visual Studio'nun başlattığı uygulamaya geçmez; bu yüzden ayrıca okunur.
    /// </summary>
    public static string? AnahtariOku()
    {
        string? deger = Temizle(Environment.GetEnvironmentVariable(AnahtarOrtamDegiskeni));
        if (deger is null && OperatingSystem.IsWindows())
            deger = Temizle(Environment.GetEnvironmentVariable(AnahtarOrtamDegiskeni, EnvironmentVariableTarget.User));
        return deger;
    }

    private static string? Temizle(string? deger) => string.IsNullOrWhiteSpace(deger) ? null : deger.Trim();

    /// <summary>
    /// "Yeniden dene": anahtarı yeniden okur (kaynak verildiyse), kota beklemesini sıfırlar ve Gemini'ye kısa bir
    /// deneme isteği atar. Başarılıysa kaynak "Gemini" olur ve true döner; değilse yeni neden SonNeden'e
    /// (ve günlüğe) yazılır, false döner. Kullanıcı iptal ederse OperationCanceledException iletilir.
    /// </summary>
    public async Task<bool> YenidenDeneAsync(CancellationToken iptal)
    {
        if (_anahtarKaynagi is not null)
            _anahtar = Temizle(_anahtarKaynagi());
        _kotaBitis = null;   // kullanıcı bilerek istedi: 1 dakikalık bekleme beklenmez
        _gunluk?.Yaz(GunlukKaynagi, "Yeniden deneme istendi");

        try
        {
            if (KullanilamamaNedeni() is { } neden)
                throw neden;
            await GeminiyeSorAsync(DenemeTalimati, [], DenemeSorusu, iptal);
            GeminiyeDon();
            return true;
        }
        catch (YapayZekaYanitiAlinamadiException ex)
        {
            YedegeDus(ex, "Yeniden deneme başarısız");
            return false;
        }
    }

    public async Task<string> CevapUretAsync(string sistemTalimati, List<SohbetMesaji> gecmis, string kullaniciMesaji, CancellationToken iptal)
    {
        try
        {
            if (KullanilamamaNedeni() is { } neden)
                throw neden;
            if (_kotaBitis is { } bitis && _zaman.GetUtcNow() < bitis)
                throw new YapayZekaYanitiAlinamadiException(YapayZekaHataTuru.Kota, "Gemini kotası doldu (HTTP 429); bir dakika yedek kullanılıyor");

            string cevap = await GeminiyeSorAsync(sistemTalimati, gecmis, kullaniciMesaji, iptal);
            GeminiyeDon();
            return cevap;
        }
        catch (YapayZekaYanitiAlinamadiException ex)
        {
            // Uygulama çökmesin: aynı soruyu çevrimdışı yedeğe sor.
            YedegeDus(ex, "Çevrimdışı yedeğe düşüldü");
            return await _yedek.CevapUretAsync(sistemTalimati, gecmis, kullaniciMesaji, iptal);
        }
    }

    /// <summary>
    /// Doğal dille emir için yapılandırılmış yanıt: şema API'ye "responseSchema" olarak verilir, model serbest metin
    /// yazamaz, yalnızca şemaya uyan JSON döndürür (sıcaklık 0: aynı cümleye aynı cevap). Geçmiş gönderilmez; her
    /// emir cümlesi tek başına değerlendirilir. Gemini kullanılamazsa, sohbetteki gibi, çevrimdışı yedeğe düşülür.
    /// Dönen JSON'a yine de güvenilmez; doğrulama EmirTaslagiAyiklayici'dadır.
    /// </summary>
    public async Task<string> JsonUretAsync(string sistemTalimati, string kullaniciMesaji, string sema, CancellationToken iptal)
    {
        try
        {
            if (KullanilamamaNedeni() is { } neden)
                throw neden;
            if (_kotaBitis is { } bitis && _zaman.GetUtcNow() < bitis)
                throw new YapayZekaYanitiAlinamadiException(YapayZekaHataTuru.Kota, "Gemini kotası doldu (HTTP 429); bir dakika yedek kullanılıyor");

            string json = await GeminiyeSorAsync(sistemTalimati, [], kullaniciMesaji, iptal, sema);
            GeminiyeDon();
            return json;
        }
        catch (YapayZekaYanitiAlinamadiException ex) when (_yedek is IYapilandirilmisYanitServisi)
        {
            YedegeDus(ex, "Çevrimdışı yedeğe düşüldü");
            return await ((IYapilandirilmisYanitServisi)_yedek).JsonUretAsync(sistemTalimati, kullaniciMesaji, sema, iptal);
        }
    }

    /// <summary>Gemini cevap verdi: gösterge yeşile döner; önceden yedekteysek bu da günlüğe yazılır.</summary>
    private void GeminiyeDon()
    {
        if (SonNeden is not null || AktifKaynak != Ad)
            _gunluk?.Yaz(GunlukKaynagi, $"Gemini yeniden yanıt veriyor (model: {Model})");
        AktifKaynak = Ad;
        SonNeden = null;
    }

    /// <summary>Yedeğe geçer, nedeni saklar ve günlüğe "[Tür] ayrıntı" olarak yazar.</summary>
    private void YedegeDus(YapayZekaYanitiAlinamadiException hata, string baslik)
    {
        AktifKaynak = _yedek.AktifKaynak;
        SonNeden = new YedekNedeni(hata.Tur, hata.Message, _zaman.GetUtcNow());
        _gunluk?.Yaz(GunlukKaynagi, $"{baslik} [{SonNeden.KisaMetin}]: {SonNeden.Ayrinti}");
    }

    private YapayZekaYanitiAlinamadiException? KullanilamamaNedeni() =>
        _anahtar is null ? new(YapayZekaHataTuru.AnahtarYok, $"{AnahtarOrtamDegiskeni} tanımlı değil")
        : _ayarlar is null ? new(YapayZekaHataTuru.AyarHatasi, _ayarHatasi ?? "Gemini ayarları okunamadı")
        : null;

    private async Task<string> GeminiyeSorAsync(string sistemTalimati, List<SohbetMesaji> gecmis, string kullaniciMesaji, CancellationToken iptal,
        string? sema = null)
    {
        var ayarlar = _ayarlar!;
        var adres = new Uri(ayarlar.UcNokta, $"models/{Uri.EscapeDataString(ayarlar.Model)}:generateContent");
        using var istek = new HttpRequestMessage(HttpMethod.Post, adres)
        {
            Content = new StringContent(IstekGovdesi(sistemTalimati, gecmis, kullaniciMesaji, sema), Encoding.UTF8, "application/json"),
        };
        istek.Headers.Add("x-goog-api-key", _anahtar);

        // Zaman aşımı ve kullanıcının iptali tek token'da birleşir; hangisinin tetiklendiğine catch'te bakılır.
        using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal);
        sure.CancelAfter(ayarlar.ZamanAsimi);
        try
        {
            using var yanit = await _http.SendAsync(istek, sure.Token);
            string govde = await yanit.Content.ReadAsStringAsync(sure.Token);
            if (!yanit.IsSuccessStatusCode)
                throw HttpHatasi(yanit.StatusCode, govde);

            return YanitiCozumle(govde);
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested)
        {
            throw;   // kullanıcı vazgeçti / pencere kapandı: yedeğe düşmeye gerek yok
        }
        catch (OperationCanceledException ex)
        {
            throw new YapayZekaYanitiAlinamadiException(YapayZekaHataTuru.ZamanAsimi,
                $"Gemini {ayarlar.ZamanAsimi.TotalSeconds:0.#} sn içinde yanıt vermedi", ex);
        }
        catch (HttpRequestException ex)
        {
            // Hata mesajında anahtar geçmesin diye maskelenir.
            throw new YapayZekaYanitiAlinamadiException(YapayZekaHataTuru.AgHatasi, $"Gemini bağlantı hatası: {Maskele(ex.Message)}", ex);
        }
    }

    /// <summary>
    /// Başarısız HTTP yanıtını türüne ayırır; gövdedeki hata mesajı (varsa) ayrıntıya eklenir, anahtar maskelenir.
    ///   401/403 ya da 400 + API_KEY_INVALID → geçersiz anahtar (Gemini geçersiz anahtarda çoğunlukla 400 döndürür)
    ///   429 → kota (1 dakika Gemini'ye istek atılmaz); diğerleri → sunucu hatası
    /// </summary>
    private YapayZekaYanitiAlinamadiException HttpHatasi(HttpStatusCode kod, string govde)
    {
        string ek = HataMesajiniCoz(govde) is { } mesaj ? $": {Maskele(mesaj)}" : "";
        int sayi = (int)kod;

        if (kod == HttpStatusCode.TooManyRequests)
        {
            _kotaBitis = _zaman.GetUtcNow() + KotaBeklemesi;
            return new(YapayZekaHataTuru.Kota, $"Gemini kotası aşıldı (HTTP 429){ek}");
        }
        if (kod is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ||
            (kod == HttpStatusCode.BadRequest && govde.Contains("API_KEY_INVALID", StringComparison.Ordinal)))
            return new(YapayZekaHataTuru.GecersizAnahtar, $"Gemini HTTP {sayi} (API anahtarı geçersiz veya yetkisiz){ek}");
        return new(YapayZekaHataTuru.SunucuHatasi, $"Gemini HTTP {sayi} döndürdü{ek}");
    }

    /// <summary>Hata gövdesi örneği: {"error":{"code":400,"message":"API key not valid...","status":"INVALID_ARGUMENT"}}</summary>
    private static string? HataMesajiniCoz(string govde)
    {
        try
        {
            string? mesaj = JsonSerializer.Deserialize<HataYanitiJson>(govde, JsonAyarlari)?.Error?.Message?.Trim();
            if (string.IsNullOrEmpty(mesaj))
                return null;
            return mesaj.Length > EnUzunHataMesaji ? mesaj[..EnUzunHataMesaji] + "…" : mesaj;
        }
        catch (JsonException)
        {
            return null;   // gövde JSON değilse yalnızca HTTP kodu yeter
        }
    }

    /// <summary>
    /// generateContent gövdesi. Sistem talimatı ayrı alanda gider; geçmiş "user"/"model" rolleriyle sırayla eklenir,
    /// en sona yeni soru konur.
    /// </summary>
    private static string IstekGovdesi(string sistemTalimati, List<SohbetMesaji> gecmis, string kullaniciMesaji, string? sema)
    {
        var icerikler = gecmis
            .Select(m => new Icerik(m.Rol == SohbetRolu.Kullanici ? "user" : "model", [new Parca(m.Metin)]))
            .Append(new Icerik("user", [new Parca(kullaniciMesaji)]))
            .ToList();

        var govde = new IstekGovdesiJson(
            SystemInstruction: new Icerik(null, [new Parca(sistemTalimati)]),
            Contents: icerikler,
            GenerationConfig: sema is null
                ? new UretimAyari(Sicaklik)
                : new UretimAyari(0, "application/json", JsonDocument.Parse(sema).RootElement.Clone()));   // yalnızca şemaya uyan JSON
        return JsonSerializer.Serialize(govde, JsonAyarlari);
    }

    /// <summary>
    /// Yanıt örneği: {"candidates":[{"content":{"parts":[{"text":"..."}],"role":"model"},"finishReason":"STOP"}]}
    /// Metin parçaları birleştirilir ("thought" parçaları atlanır). Güvenlik filtresi cevabı engellerse aday ya da metin gelmez.
    /// </summary>
    private static string YanitiCozumle(string govde)
    {
        YanitJson? yanit;
        try
        {
            yanit = JsonSerializer.Deserialize<YanitJson>(govde, JsonAyarlari);
        }
        catch (JsonException ex)
        {
            throw new YapayZekaYanitiAlinamadiException(YapayZekaHataTuru.BozukYanit, "Gemini yanıtı geçerli JSON değil", ex);
        }

        string metin = string.Concat(yanit?.Candidates?.FirstOrDefault()?.Content?.Parts?.Where(p => p.Thought != true).Select(p => p.Text) ?? []).Trim();
        if (metin.Length == 0)
        {
            string? neden = yanit?.PromptFeedback?.BlockReason ?? yanit?.Candidates?.FirstOrDefault()?.FinishReason;
            throw new YapayZekaYanitiAlinamadiException(YapayZekaHataTuru.BozukYanit, $"Gemini metin döndürmedi{(neden is null ? "" : $" ({neden})")}");
        }
        return metin;
    }

    private string Maskele(string metin) => _anahtar is null ? metin : metin.Replace(_anahtar, "***");

    // ---- JSON şekilleri (yalnızca bu sınıf kullanır) ----
    private sealed record Parca(string? Text, bool? Thought = null);   // Thought: modelin "düşünme" parçası, kullanıcıya gösterilmez
    private sealed record Icerik(string? Role, List<Parca>? Parts);
    private sealed record UretimAyari(double Temperature, string? ResponseMimeType = null, JsonElement? ResponseSchema = null);
    private sealed record IstekGovdesiJson(Icerik SystemInstruction, List<Icerik> Contents, UretimAyari GenerationConfig);
    private sealed record Aday(Icerik? Content, string? FinishReason);
    private sealed record GeriBildirim(string? BlockReason);
    private sealed record YanitJson(List<Aday>? Candidates, GeriBildirim? PromptFeedback);
    private sealed record HataJson(string? Message);
    private sealed record HataYanitiJson(HataJson? Error);
}
