namespace PortfolioSim.Business.YapayZeka;

/// <summary>Sohbette mesajı kimin yazdığı.</summary>
public enum SohbetRolu
{
    Kullanici,
    Asistan,
}

/// <summary>
/// Sohbetteki tek bir mesaj. Değiştirilemez (record): gönderildikten sonra içeriği değişmez.
/// Sohbet geçmişi yalnızca bellekte tutulur, veritabanına yazılmaz.
/// </summary>
/// <param name="Kaynak">Asistan mesajında cevabı üreten servis ("Gemini", "Çevrimdışı yedek"); kullanıcı mesajında null.</param>
public sealed record SohbetMesaji(SohbetRolu Rol, string Metin, DateTime Zaman, string? Kaynak = null)
{
    public static SohbetMesaji Kullanicidan(string metin) => new(SohbetRolu.Kullanici, metin, DateTime.Now);

    public static SohbetMesaji Asistandan(string metin, string kaynak) => new(SohbetRolu.Asistan, metin, DateTime.Now, kaynak);
}
