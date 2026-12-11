using System.Text.Json;
using System.Text.Json.Serialization;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Doğal dille emir: modelden istenecek JSON'un şeması ve talimatı, gelen JSON'un çözülmesi ve DOĞRULANMASI.
///
/// Temel ilke: modele güvenilmez. Model yalnızca cümleden alanları çıkarır; hepsi burada C# ile kontrol edilir:
///   1. Alanlar dolu mu? (sembol, yön, tür, adet; limit/stop için fiyat)
///   2. Sembol varlık listesinde mi? Değilse reddedilir ve mevcut semboller önerilir.
///   3. Tür ile fiyat tutarlı mı? Piyasa emrinde fiyat olmaz; limit/stop emrinde fiyat zorunludur.
///   4. Emir kuralları (adet &gt; 0, hissede tam adet, üst sınır, fiyat &gt; 0): yeni kural yazılmaz, taslaktan gerçek
///      Emir alt sınıfı üretilir ve kendi constructor'ı kontrol eder (GecersizEmirException).
/// Herhangi bir adım tutmazsa emir OLUŞTURULMAZ; kullanıcıya neyin anlaşılmadığı soru olarak söylenir.
/// </summary>
public static class EmirTaslagiAyiklayici
{
    /// <summary>
    /// Modelin uyacağı şema (Gemini "responseSchema" biçimi). Her alan zorunlu ama null olabilir: model bilmediği
    /// alanı boş bırakır, uydurmaz. Yön ve tür yalnızca listedeki değerleri alabilir.
    /// </summary>
    public const string Sema = """
        {
          "type": "OBJECT",
          "properties": {
            "sembol":   { "type": "STRING", "nullable": true },
            "yon":      { "type": "STRING", "nullable": true, "enum": ["Al", "Sat"] },
            "emirTuru": { "type": "STRING", "nullable": true, "enum": ["Piyasa", "Limit", "Stop"] },
            "adet":     { "type": "NUMBER", "nullable": true },
            "fiyat":    { "type": "NUMBER", "nullable": true }
          },
          "required": ["sembol", "yon", "emirTuru", "adet", "fiyat"],
          "propertyOrdering": ["sembol", "yon", "emirTuru", "adet", "fiyat"]
        }
        """;

    /// <summary>Örnek cümle: soru metinlerinde ve arayüzdeki hazır örnekte kullanılır.</summary>
    public const string OrnekCumle = "AAPL'yi 340 dolardan 5 adet al";

    private static readonly JsonSerializerOptions JsonAyarlari = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,   // model "340" yazarsa da okunur
    };

    /// <summary>Modelin talimatı: kurallar (Talimatlar/EmirAyiklama.txt) + kullanılabilir varlıkların listesi.</summary>
    public static string Talimat(IEnumerable<Varlik> varliklar) =>
        SistemTalimati.KaynakOku("EmirAyiklama.txt") + Environment.NewLine +
        string.Join(Environment.NewLine, varliklar.Select(v => $"- {v.Sembol}: {v.Ad} ({v.Tur}, fiyat {v.ParaBirimi} cinsinden)"));

    /// <summary>
    /// Modelin yanıtını çözer. Yanıt JSON değilse ya da beklenen biçimde değilse null (emir oluşturulmaz).
    /// Model JSON'u ```json ... ``` içine sarmışsa ya da önüne/arkasına metin eklemişse yalnızca { ... } kısmı alınır.
    /// </summary>
    public static HamEmirTaslagi? JsonuCoz(string? yanit)
    {
        if (string.IsNullOrWhiteSpace(yanit))
            return null;
        int bas = yanit.IndexOf('{');
        int son = yanit.LastIndexOf('}');
        if (bas < 0 || son <= bas)
            return null;
        try
        {
            return JsonSerializer.Deserialize<HamEmirTaslagi>(yanit[bas..(son + 1)], JsonAyarlari);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Ham taslağı doğrular. Geçerliyse taslağı ve ondan üretilen (kaydedilmemiş) Emir alt sınıfını, değilse
    /// kullanıcıya sorulacak Türkçe soruyu döndürür. Hiçbir zaman istisna fırlatmaz.
    /// </summary>
    /// <param name="varliklar">Varlık listesi (veritabanındaki katalog).</param>
    /// <param name="hesap">Emrin verileceği aktif simülasyon; Emir constructor'ı için gerekir, değiştirilmez.</param>
    public static EmirTaslagiKarari Dogrula(HamEmirTaslagi? ham, IReadOnlyList<Varlik> varliklar, Hesap hesap)
    {
        if (ham is null)
            return EmirTaslagiKarari.Sor(
                "Emrini anlayamadım. Hangi varlıktan kaç adet alıp satmak istediğini yazar mısın? " +
                $"Örneğin: \"{OrnekCumle}\".");

        // 1) Sembol: boşsa sor, listede yoksa reddet ve mevcutları öner.
        string? sembol = ham.Sembol?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(sembol))
            return EmirTaslagiKarari.Sor("Hangi varlık için emir vermek istiyorsun? Örneğin AAPL, THYAO ya da USDTRY.");
        var varlik = varliklar.FirstOrDefault(v => string.Equals(v.Sembol, sembol, StringComparison.OrdinalIgnoreCase));
        if (varlik is null)
            return EmirTaslagiKarari.Sor(
                $"\"{sembol}\" bu simülasyondaki varlıklar arasında yok, bu yüzden emir oluşturmadım. " +
                $"Kullanabileceğin semboller: {string.Join(", ", varliklar.Select(v => v.Sembol))}. Hangisini kastettin?");

        // 2) Eksik ya da tanınmayan alanlar: hepsi tek seferde sorulur.
        var sorular = new List<string>();
        EmirYonu? yon = AdlaCoz<EmirYonu>(ham.Yon);
        EmirTuru? tur = AdlaCoz<EmirTuru>(ham.EmirTuru);

        if (yon is null)
            sorular.Add($"{varlik.Sembol} için alış mı yoksa satış mı yapmak istiyorsun?");
        if (ham.Adet is null)
            sorular.Add($"Kaç adet {varlik.Sembol} {(yon == EmirYonu.Sat ? "satmak" : "almak")} istiyorsun?");
        if (tur is null)
            sorular.Add("Emir türünü anlayamadım: hemen güncel fiyattan (piyasa), belirli bir fiyattan (limit) " +
                        "ya da fiyat bir seviyeyi geçince (stop) mi olsun?");

        // 3) Tür ile fiyat tutarlı mı?
        if (tur == EmirTuru.Piyasa && ham.Fiyat is not null)
            sorular.Add($"Piyasa emri güncel fiyattan hemen gerçekleşir, fiyat almaz; ama {ham.Fiyat} fiyatı da geçiyor. " +
                        "Bu fiyattan işlem istiyorsan limit emri mi demek istedin?");
        else if (tur is EmirTuru.Limit or EmirTuru.Stop && ham.Fiyat is null)
            sorular.Add($"{tur} emri için fiyat gerekli. Hangi fiyattan ({varlik.ParaBirimi})?");

        if (sorular.Count > 0)
            return EmirTaslagiKarari.Sor("Emri oluşturmadım, birkaç şeyi netleştirmem gerekiyor: " + string.Join(" ", sorular));

        // 4) Emir kuralları: mevcut Domain kuralları (Emir/LimitEmri/StopEmri constructor'ları) uygulanır.
        var taslak = new EmirTaslagi(varlik.Sembol, yon!.Value, tur!.Value, ham.Adet!.Value,
            tur == EmirTuru.Piyasa ? null : ham.Fiyat);
        try
        {
            var emir = taslak.EmirOlustur(hesap, varlik);
            return new EmirTaslagiKarari(taslak, emir, null);
        }
        catch (GecersizEmirException ex)
        {
            return EmirTaslagiKarari.Sor($"Emri oluşturmadım: {ex.Message} Düzeltip yeniden yazar mısın?");
        }
    }

    /// <summary>"Al", "sat", "LIMIT" gibi bir adı enum'a çevirir; boş, sayısal ("1") ya da tanınmayan değerde null.</summary>
    private static T? AdlaCoz<T>(string? ad) where T : struct, Enum =>
        !string.IsNullOrWhiteSpace(ad) && ad.Trim().All(char.IsLetter) && Enum.TryParse<T>(ad.Trim(), ignoreCase: true, out var deger)
            ? deger
            : null;
}
