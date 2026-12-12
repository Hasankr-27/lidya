using System.IO;
using System.Text.Json;

namespace Lidya.UI.Sunum;

/// <summary>
/// Yalnızca görünümle ilgili küçük kullanıcı tercihleri (ör. hazır sorular paneli açık mı).
/// İş verisi değildir; bu yüzden veritabanına değil, uygulamanın yanındaki küçük bir JSON dosyasına yazılır.
/// Dosya yoksa ya da bozuksa varsayılanlar kullanılır; okuma/yazma hatası uygulamayı durdurmaz.
/// </summary>
public sealed class ArayuzTercihleri
{
    public const string DosyaAdi = "arayuz-tercihleri.json";

    /// <summary>Asistan sekmesindeki "Hazır sorular" paneli açık mı (varsayılan: açık).</summary>
    public bool HazirSorularAcik { get; set; } = true;

    private static string Yol => Path.Combine(AppContext.BaseDirectory, DosyaAdi);

    /// <summary>Kayıtlı tercihleri okur; okunamazsa varsayılanlarla yeni bir nesne döner.</summary>
    public static ArayuzTercihleri Oku()
    {
        try
        {
            if (File.Exists(Yol))
                return JsonSerializer.Deserialize<ArayuzTercihleri>(File.ReadAllText(Yol)) ?? new ArayuzTercihleri();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Bozuk ya da erişilemeyen dosya: varsayılanlarla devam edilir.
        }
        return new ArayuzTercihleri();
    }

    /// <summary>Tercihleri dosyaya yazar; yazılamazsa sessizce vazgeçer (yalnızca görünüm tercihi).</summary>
    public void Kaydet()
    {
        try
        {
            File.WriteAllText(Yol, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Klasör yazılamıyorsa tercih yalnızca bu oturumda geçerli kalır.
        }
    }
}
