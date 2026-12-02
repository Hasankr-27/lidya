using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Asistan sohbetini yönetir; arayüz yalnızca bu sınıfı çağırır (iş mantığı arayüze yazılmaz).
///   - Soruyu doğrular (boş veya çok uzun olamaz).
///   - Modele tüm geçmişi değil, yalnızca son <see cref="BaglamMesajSayisi"/> mesajı bağlam olarak gönderir.
///   - Sohbet geçmişini BELLEKTE tutar; veritabanına yazmaz. Uygulama kapanınca sohbet silinir.
/// Hangi yapay zeka servisiyle konuştuğunu bilmez: IYapayZekaServisi (Gemini ya da çevrimdışı yedek) dışarıdan verilir.
/// </summary>
public sealed class AsistanServisi
{
    /// <summary>Modele bağlam olarak gönderilen en fazla mesaj sayısı.</summary>
    public const int BaglamMesajSayisi = 10;

    /// <summary>Bir sorunun en fazla karakter sayısı.</summary>
    public const int EnUzunSoru = 1000;

    private readonly IYapayZekaServisi _servis;
    private readonly string _sistemTalimati;
    private readonly List<SohbetMesaji> _gecmis = new();

    public AsistanServisi(IYapayZekaServisi servis, string sistemTalimati)
    {
        _servis = servis;
        _sistemTalimati = sistemTalimati;
    }

    /// <summary>Tüm sohbet (en eskiden yeniye). Dışarıdan değiştirilemez.</summary>
    public IReadOnlyList<SohbetMesaji> Gecmis => _gecmis;

    /// <summary>Son cevabı veren servis: "Gemini" veya "Çevrimdışı yedek".</summary>
    public string AktifKaynak => _servis.AktifKaynak;

    /// <summary>Kullanılan servis (örn. GeminiServisi ise son hatayı göstermek için).</summary>
    public IYapayZekaServisi Servis => _servis;

    /// <summary>
    /// Soruyu sorar, cevabı geçmişe ekleyip döndürür. Soru ile cevap geçmişe birlikte eklenir;
    /// istek iptal edilirse geçmiş değişmez.
    /// </summary>
    /// <exception cref="GecersizSoruException">Soru boş veya çok uzun.</exception>
    public async Task<SohbetMesaji> SorAsync(string soru, CancellationToken iptal = default)
    {
        soru = Dogrula(soru);

        string cevap = await _servis.CevapUretAsync(_sistemTalimati, BaglamMesajlari(), soru, iptal);

        var cevapMesaji = SohbetMesaji.Asistandan(cevap, _servis.AktifKaynak);
        _gecmis.Add(SohbetMesaji.Kullanicidan(soru));
        _gecmis.Add(cevapMesaji);
        return cevapMesaji;
    }

    /// <summary>
    /// Uygulamanın asistanını kurar: Gemini (anahtar GEMINI_API_KEY'den, model/uç nokta yapayzeka.json'dan),
    /// kullanılamazsa çevrimdışı yedek. Arayüz yalnızca bu metodu çağırır.
    /// </summary>
    /// <param name="komisyonOrani">Emir motorunun oranı; talimatta ve yedek cevapta aynı oran anlatılır.</param>
    public static AsistanServisi Kur(HttpClient http, decimal komisyonOrani)
    {
        var yedek = new SahteYapayZekaServisi(komisyonOrani);
        var ayarlar = GeminiAyarlari.Oku(out string? ayarHatasi);
        var gemini = new GeminiServisi(http, GeminiServisi.AnahtariOku(), ayarlar, yedek, ayarHatasi);
        return new AsistanServisi(gemini, SistemTalimati.Olustur(komisyonOrani));
    }

    /// <summary>Modele gönderilecek bağlam: geçmişin son 10 mesajı (kopyası).</summary>
    public List<SohbetMesaji> BaglamMesajlari() => _gecmis.TakeLast(BaglamMesajSayisi).ToList();

    /// <summary>Sohbeti siler (yalnızca bellekteki geçmiş).</summary>
    public void Temizle() => _gecmis.Clear();

    private static string Dogrula(string? soru)
    {
        string temiz = soru?.Trim() ?? "";
        if (temiz.Length == 0)
            throw new GecersizSoruException("Lütfen bir soru yazın.");
        if (temiz.Length > EnUzunSoru)
            throw new GecersizSoruException($"Soru en fazla {EnUzunSoru} karakter olabilir (şu an {temiz.Length}).");
        return temiz;
    }
}
