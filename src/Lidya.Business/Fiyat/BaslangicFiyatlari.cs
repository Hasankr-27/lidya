using System.Text.Json;
using Lidya.Business.Gunluk;
using Lidya.Domain.Enums;
using Lidya.Domain.Modeller;

namespace Lidya.Business.Fiyat;

/// <summary>
/// Simülasyonun başlangıç fiyatları ve nereden geldikleri.
/// </summary>
/// <param name="Fiyatlar">Tüm semboller: dosyadan gelen BIST fiyatları + geri kalanlar için gömülü örnek değerler.</param>
/// <param name="DosyadanGelenler">Fiyatı dosyadan okunan semboller (referans sıfırlaması yalnızca bunlara uygulanır).</param>
/// <param name="Kaynak">Dosyadaki "kaynak" alanı (ör. "Midas"); dosya kullanılmadıysa null.</param>
/// <param name="GuncellemeTarihi">Dosyadaki "guncellemeTarihi"; dosya kullanılmadıysa veya yazılmamışsa null.</param>
public sealed record BaslangicFiyatlari(
    IReadOnlyDictionary<string, decimal> Fiyatlar,
    IReadOnlyDictionary<string, decimal> DosyadanGelenler,
    string? Kaynak,
    DateOnly? GuncellemeTarihi)
{
    /// <summary>Dosya yok/bozuk olduğunda kullanılan değerler: yalnızca gömülü örnek fiyatlar.</summary>
    public static BaslangicFiyatlari Gomulu { get; } = new(
        SimuleFiyatSaglayici.OrnekBaslangicFiyatlari,
        new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase), null, null);
}

/// <summary>
/// BIST hisselerinin başlangıç fiyatlarını exe'nin yanındaki <see cref="DosyaAdi"/> dosyasından okur. Örnek:
/// <code>
/// { "guncellemeTarihi": "2026-12-15", "kaynak": "Midas", "fiyatlar": { "ASELS": 349.00, "GARAN": 137.00 } }
/// </code>
/// BIST'in gerçek fiyat kaynağı bağlı olmadığı için simülasyon bu fiyatlardan başlar ve ±bandı bu fiyata göre hesaplar.
/// Dosyayı güncellemek, kodu değiştirmeden BIST fiyatlarını güncel tutmanın yoludur.
///
/// Hata durumları uygulamayı durdurmaz, günlüğe yazılır:
///   - dosya yok ya da okunamıyor / JSON bozuk → tüm semboller gömülü örnek değerlerle başlar;
///   - BIST dışı ya da bilinmeyen sembol, sıfır/negatif fiyat → o satır atlanır;
///   - dosyada olmayan BIST hissesi → gömülü örnek değerle başlar.
/// </summary>
public static class BaslangicFiyatlariDosyasi
{
    public const string DosyaAdi = "baslangic-fiyatlari.json";
    private const string GunlukKaynagi = "Başlangıç fiyatları";

    private static readonly IReadOnlyDictionary<string, Piyasa> KatalogPiyasalari =
        VarlikKatalogu.Olustur().ToDictionary(v => v.Sembol, v => v.Piyasa, StringComparer.OrdinalIgnoreCase);

    /// <summary>Dosyanın varsayılan yeri: exe'nin yanı.</summary>
    public static string VarsayilanYol => Path.Combine(AppContext.BaseDirectory, DosyaAdi);

    /// <param name="yol">Dosya yolu; verilmezse <see cref="VarsayilanYol"/>.</param>
    /// <param name="gunluk">Dosya yok/bozuk ve atlanan satırlar buraya yazılır.</param>
    public static BaslangicFiyatlari Oku(string? yol = null, IUygulamaGunlugu? gunluk = null)
    {
        yol ??= VarsayilanYol;
        if (!File.Exists(yol))
        {
            gunluk?.Yaz(GunlukKaynagi, $"{DosyaAdi} bulunamadı ({yol}); BIST hisseleri gömülü örnek fiyatlarla başlıyor.");
            return BaslangicFiyatlari.Gomulu;
        }

        try
        {
            using var belge = JsonDocument.Parse(File.ReadAllText(yol));
            var sonuc = Coz(belge.RootElement, gunluk);

            // Başarılı okuma da günlüğe yazılır: hangi dosyanın, hangi fiyatlarla kullanıldığı sonradan görülebilsin.
            string fiyatlar = string.Join(", ", sonuc.DosyadanGelenler.OrderBy(f => f.Key)
                .Select(f => $"{f.Key} {f.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
            gunluk?.Yaz(GunlukKaynagi, $"{DosyaAdi} okundu ({yol}); kaynak: {sonuc.Kaynak ?? "-"}, " +
                                       $"tarih: {sonuc.GuncellemeTarihi?.ToString("yyyy-MM-dd") ?? "-"}; {fiyatlar}");
            return sonuc;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException
                                       or FormatException)
        {
            gunluk?.Yaz(GunlukKaynagi, $"{DosyaAdi} okunamadı ({ex.Message}); BIST hisseleri gömülü örnek fiyatlarla başlıyor.");
            return BaslangicFiyatlari.Gomulu;
        }
    }

    private static BaslangicFiyatlari Coz(JsonElement kok, IUygulamaGunlugu? gunluk)
    {
        if (kok.ValueKind != JsonValueKind.Object
            || !kok.TryGetProperty("fiyatlar", out var fiyatlarJson) || fiyatlarJson.ValueKind != JsonValueKind.Object)
            throw new FormatException("\"fiyatlar\" nesnesi yok");

        var dosyadan = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var satir in fiyatlarJson.EnumerateObject())
        {
            string sembol = satir.Name.Trim().ToUpperInvariant();
            if (!KatalogPiyasalari.TryGetValue(sembol, out var piyasa) || piyasa != Piyasa.BIST)
            {
                gunluk?.Yaz(GunlukKaynagi, $"{sembol}: BIST hissesi değil, atlandı.");
                continue;
            }
            if (satir.Value.ValueKind != JsonValueKind.Number || !satir.Value.TryGetDecimal(out var fiyat) || fiyat <= 0)
            {
                gunluk?.Yaz(GunlukKaynagi, $"{sembol}: geçersiz fiyat ({satir.Value.GetRawText()}), gömülü değer kullanılıyor.");
                continue;
            }
            dosyadan[sembol] = fiyat;
        }

        // Dosyada olmayan BIST hisseleri gömülü değerle başlar; bunu da günlüğe yazalım ki fark edilsin.
        foreach (var (sembol, piyasa) in KatalogPiyasalari)
            if (piyasa == Piyasa.BIST && !dosyadan.ContainsKey(sembol))
                gunluk?.Yaz(GunlukKaynagi, $"{sembol}: dosyada yok, gömülü örnek fiyatla başlıyor.");

        var tumu = new Dictionary<string, decimal>(SimuleFiyatSaglayici.OrnekBaslangicFiyatlari, StringComparer.OrdinalIgnoreCase);
        foreach (var (sembol, fiyat) in dosyadan)
            tumu[sembol] = fiyat;

        string? kaynak = kok.TryGetProperty("kaynak", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null;
        DateOnly? tarih = kok.TryGetProperty("guncellemeTarihi", out var t) && t.ValueKind == JsonValueKind.String
                          && DateOnly.TryParseExact(t.GetString(), "yyyy-MM-dd", out var gun) ? gun : null;
        return new BaslangicFiyatlari(tumu, dosyadan, kaynak, tarih);
    }
}
