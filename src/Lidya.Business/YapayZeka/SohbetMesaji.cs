using Lidya.Business.Gorunum;
using Lidya.Business.Portfoy;
using Lidya.Business.Sirket;

namespace Lidya.Business.YapayZeka;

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
/// <param name="PortfoyVerisiKullanildi">Asistan mesajında: cevap üretilirken portföy özeti modele gönderildi mi?</param>
/// <param name="Varliklar">Asistan mesajında: özeti modele gönderilen varlıkların sembolleri (yoksa null/boş).</param>
/// <param name="Haberler">Asistan mesajında: modele verilen haber başlıkları (arayüz kaynak ve tarihleriyle ayrıca listeler).</param>
/// <param name="Kartlar">Asistan mesajında: koddan hesaplanan görünüm kartları (arayüz cevabın üstünde çizer).</param>
/// <param name="PiyasaVerisiKullanildi">Asistan mesajında: piyasa görünümü (tüm katalog) modele gönderildi mi?</param>
/// <param name="HaberNotlari">
/// Asistan mesajında: haberi listelenemeyen varlıklar için "AAPL: Bu dönemde haber bulunamadı" ya da
/// "AAPL: Haberlere ulaşılamadı: neden". Arayüz bunu modelden bağımsız olarak gösterir.
/// </param>
/// <param name="EmirTaslagi">
/// Asistan mesajında: doğal dille verilen emrin sonucu. Taslak doluysa arayüz onay kartı gösterir; emir kaydedilmemiştir.
/// </param>
/// <param name="Risk">
/// Asistan mesajında: risk sorusunda koddan hesaplanan dağılım. Arayüz cevabın üstünde grafik kartı çizer;
/// metindeki rakamlar da aynı nesneden gelir.
/// </param>
/// <param name="IptalTaslagi">
/// Asistan mesajında: emir iptali isteğinin sonucu. Emirler doluysa arayüz "İptal et" düğmeli kart gösterir;
/// hiçbir emir iptal edilmiş değildir.
/// </param>
public sealed record SohbetMesaji(SohbetRolu Rol, string Metin, DateTime Zaman, string? Kaynak = null, bool PortfoyVerisiKullanildi = false,
    IReadOnlyList<string>? Varliklar = null, IReadOnlyList<HaberBasligi>? Haberler = null,
    IReadOnlyList<GorunumKarti>? Kartlar = null, bool PiyasaVerisiKullanildi = false, IReadOnlyList<string>? HaberNotlari = null,
    EmirTaslagiSonucu? EmirTaslagi = null, RiskDagilimi? Risk = null, EmirIptalTaslagi? IptalTaslagi = null)
{
    public static SohbetMesaji Kullanicidan(string metin) => new(SohbetRolu.Kullanici, metin, DateTime.Now);

    public static SohbetMesaji Asistandan(string metin, string kaynak, bool portfoyVerisiKullanildi = false) =>
        new(SohbetRolu.Asistan, metin, DateTime.Now, kaynak, portfoyVerisiKullanildi);
}
