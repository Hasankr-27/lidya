using System.Text.Json;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Gemini bağlantı ayarları. Model adı ve uç nokta koda gömülmez; exe'nin yanındaki yapayzeka.json dosyasından
/// okunur (dosya Business projesinden çıktı klasörüne kopyalanır). İstenirse ortam değişkenleri dosyayı ezer:
///   GEMINI_MODEL    → model adı (örn. gemini-3.5-flash-lite)
///   GEMINI_ENDPOINT → uç nokta (örn. https://generativelanguage.googleapis.com/v1beta/)
/// API anahtarı bu dosyada DEĞİLDİR; yalnızca GEMINI_API_KEY ortam değişkeninden okunur (bkz. GeminiServisi).
/// </summary>
/// <param name="UcNokta">API'nin temel adresi; istek {UcNokta}models/{Model}:generateContent adresine gider.</param>
public sealed record GeminiAyarlari(Uri UcNokta, string Model, TimeSpan ZamanAsimi)
{
    public const string DosyaAdi = "yapayzeka.json";
    public const string ModelOrtamDegiskeni = "GEMINI_MODEL";
    public const string UcNoktaOrtamDegiskeni = "GEMINI_ENDPOINT";

    /// <summary>Dosyada zaman aşımı yazmıyorsa kullanılan süre.</summary>
    public static readonly TimeSpan VarsayilanZamanAsimi = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Ayarları dosyadan (ve varsa ortam değişkenlerinden) okur. Dosya yoksa, bozuksa veya model/uç nokta
    /// eksikse null döner ve nedeni <paramref name="hata"/>'ya yazılır; uygulama çökmez, asistan yedekle çalışır.
    /// </summary>
    /// <param name="dosyaYolu">Verilmezse exe'nin yanındaki yapayzeka.json.</param>
    public static GeminiAyarlari? Oku(out string? hata, string? dosyaYolu = null)
    {
        dosyaYolu ??= Path.Combine(AppContext.BaseDirectory, DosyaAdi);
        hata = null;

        string? model = null, ucNokta = null;
        double? saniye = null;
        try
        {
            if (File.Exists(dosyaYolu))
            {
                var dosya = JsonSerializer.Deserialize<AyarDosyasi>(File.ReadAllText(dosyaYolu));
                model = dosya?.Gemini?.Model;
                ucNokta = dosya?.Gemini?.UcNokta;
                saniye = dosya?.Gemini?.ZamanAsimiSaniye;
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            hata = $"{DosyaAdi} okunamadı: {ex.Message}";
            return null;
        }

        model = OrtamDegiskeni(ModelOrtamDegiskeni) ?? model;
        ucNokta = OrtamDegiskeni(UcNoktaOrtamDegiskeni) ?? ucNokta;

        if (string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(ucNokta))
        {
            hata = $"Gemini model adı veya uç noktası tanımlı değil ({DosyaAdi} ya da {ModelOrtamDegiskeni}/{UcNoktaOrtamDegiskeni})";
            return null;
        }
        if (!Uri.TryCreate(ucNokta.EndsWith('/') ? ucNokta : ucNokta + "/", UriKind.Absolute, out var adres))
        {
            hata = $"Gemini uç noktası geçerli bir adres değil: {ucNokta}";
            return null;
        }

        var sure = saniye is > 0 ? TimeSpan.FromSeconds(saniye.Value) : VarsayilanZamanAsimi;
        return new GeminiAyarlari(adres, model.Trim(), sure);
    }

    private static string? OrtamDegiskeni(string ad)
    {
        string? deger = Environment.GetEnvironmentVariable(ad);
        return string.IsNullOrWhiteSpace(deger) ? null : deger.Trim();
    }

    private sealed record AyarDosyasi(GeminiBolumu? Gemini);
    private sealed record GeminiBolumu(string? UcNokta, string? Model, double? ZamanAsimiSaniye);
}
