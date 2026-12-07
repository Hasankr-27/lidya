using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Asistanın neden çevrimdışı yedeğe düştüğü: tür, ayrıntılı açıklama ve zaman.
/// Arayüz <see cref="KisaMetin"/>'i göstergenin yanına, <see cref="Ayrinti"/>'yı ipucuna yazar.
/// </summary>
/// <param name="Tur">Hatanın türü (anahtar yok, geçersiz anahtar, kota...).</param>
/// <param name="Ayrinti">Ayrıntılı açıklama; API anahtarı içermez (GeminiServisi maskeler).</param>
/// <param name="Zaman">Yedeğe düşülen an (UTC).</param>
public sealed record YedekNedeni(YapayZekaHataTuru Tur, string Ayrinti, DateTimeOffset Zaman)
{
    /// <summary>Göstergenin yanına sığacak kadar kısa sebep.</summary>
    public string KisaMetin => KisaMetinOlustur(Tur);

    public static string KisaMetinOlustur(YapayZekaHataTuru tur) => tur switch
    {
        YapayZekaHataTuru.AnahtarYok => "anahtar yok",
        YapayZekaHataTuru.AyarHatasi => "ayar hatası",
        YapayZekaHataTuru.GecersizAnahtar => "401 geçersiz anahtar",
        YapayZekaHataTuru.Kota => "429 kota",
        YapayZekaHataTuru.ZamanAsimi => "zaman aşımı",
        YapayZekaHataTuru.AgHatasi => "ağ hatası",
        YapayZekaHataTuru.SunucuHatasi => "sunucu hatası",
        YapayZekaHataTuru.BozukYanit => "bozuk yanıt",
        _ => "bilinmeyen hata",
    };
}
