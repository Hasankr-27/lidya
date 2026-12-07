namespace PortfolioSim.Business.Gunluk;

/// <summary>
/// Uygulama günlüğü: servisler önemli olayları (ör. asistanın yedeğe düşmesi) buraya yazar.
/// Zaman damgasını günlük kendisi ekler. Dosyaya yazan <see cref="DosyaGunlugu"/>; testlerde bellekte tutan bir sahte kullanılır.
/// Günlüğe asla API anahtarı yazılmaz; çağıran taraf mesajı maskeler.
/// </summary>
public interface IUygulamaGunlugu
{
    /// <param name="kaynak">Olayı yazan bölüm, ör. "Asistan".</param>
    /// <param name="mesaj">Tek satırlık açıklama.</param>
    void Yaz(string kaynak, string mesaj);
}
