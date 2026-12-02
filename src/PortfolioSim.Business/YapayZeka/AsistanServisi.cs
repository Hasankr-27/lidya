using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Asistan sohbetini yönetir; arayüz yalnızca bu sınıfı çağırır (iş mantığı arayüze yazılmaz).
///   - Soruyu doğrular (boş veya çok uzun olamaz).
///   - Modele tüm geçmişi değil, yalnızca son <see cref="BaglamMesajSayisi"/> mesajı bağlam olarak gönderir.
///   - Soru portföyle ilgiliyse (NiyetSiniflandirici) aktif simülasyonun özetini sistem talimatının sonuna ekler;
///     genel bilgi sorusunda eklemez (gereksiz veri ve token yok).
///   - Sohbet geçmişini BELLEKTE tutar; veritabanına yazmaz. Uygulama kapanınca sohbet silinir.
/// Hangi yapay zeka servisiyle konuştuğunu bilmez: IYapayZekaServisi (Gemini ya da çevrimdışı yedek) dışarıdan verilir.
/// </summary>
public sealed class AsistanServisi
{
    /// <summary>Modele bağlam olarak gönderilen en fazla mesaj sayısı.</summary>
    public const int BaglamMesajSayisi = 10;

    /// <summary>Bir sorunun en fazla karakter sayısı.</summary>
    public const int EnUzunSoru = 1000;

    /// <summary>Özet alınamadığında talimata eklenen not: model sayı uydurmasın.</summary>
    public const string OzetYokNotu =
        "Kullanıcı portföyünü sordu ama portföy özeti şu an alınamadı. Portföy hakkında sayı verme; " +
        "verilere şu an ulaşılamadığını söyle.";

    private readonly IYapayZekaServisi _servis;
    private readonly string _sistemTalimati;
    private readonly Func<CancellationToken, Task<string?>>? _portfoyOzetiKaynagi;
    private readonly List<SohbetMesaji> _gecmis = new();

    /// <param name="portfoyOzetiKaynagi">
    /// Aktif simülasyonun özet metnini veren fonksiyon (bkz. PortfoyOzetiUreticisi). Yalnızca portföy sorusunda çağrılır;
    /// null dönerse (ör. henüz simülasyon açılmadı) özet eklenmez. Verilmezse asistan yalnızca genel bilgi verir.
    /// </param>
    public AsistanServisi(IYapayZekaServisi servis, string sistemTalimati,
        Func<CancellationToken, Task<string?>>? portfoyOzetiKaynagi = null)
    {
        _servis = servis;
        _sistemTalimati = sistemTalimati;
        _portfoyOzetiKaynagi = portfoyOzetiKaynagi;
    }

    /// <summary>Tüm sohbet (en eskiden yeniye). Dışarıdan değiştirilemez.</summary>
    public IReadOnlyList<SohbetMesaji> Gecmis => _gecmis;

    /// <summary>Son cevabı veren servis: "Gemini" veya "Çevrimdışı yedek".</summary>
    public string AktifKaynak => _servis.AktifKaynak;

    /// <summary>Kullanılan servis (örn. GeminiServisi ise son hatayı göstermek için).</summary>
    public IYapayZekaServisi Servis => _servis;

    /// <summary>Son sorunun niyeti.</summary>
    public SoruNiyeti SonNiyet { get; private set; }

    /// <summary>Son portföy sorusunda özet alınamadıysa nedeni; alındıysa null.</summary>
    public string? SonOzetHatasi { get; private set; }

    /// <summary>
    /// Soruyu sorar, cevabı geçmişe ekleyip döndürür. Soru ile cevap geçmişe birlikte eklenir;
    /// istek iptal edilirse geçmiş değişmez.
    /// </summary>
    /// <exception cref="GecersizSoruException">Soru boş veya çok uzun.</exception>
    public async Task<SohbetMesaji> SorAsync(string soru, CancellationToken iptal = default)
    {
        soru = Dogrula(soru);

        SonNiyet = NiyetSiniflandirici.Siniflandir(soru);
        string talimat = _sistemTalimati;
        bool ozetEklendi = false;
        if (SonNiyet == SoruNiyeti.Portfoy && _portfoyOzetiKaynagi is not null)
        {
            string? ozet = await OzetAlAsync(iptal);
            ozetEklendi = ozet is not null;
            talimat += Environment.NewLine + Environment.NewLine + (ozet ?? OzetYokNotu);
        }

        string cevap = await _servis.CevapUretAsync(talimat, BaglamMesajlari(), soru, iptal);

        var cevapMesaji = SohbetMesaji.Asistandan(cevap, _servis.AktifKaynak, ozetEklendi);
        _gecmis.Add(SohbetMesaji.Kullanicidan(soru));
        _gecmis.Add(cevapMesaji);
        return cevapMesaji;
    }

    /// <summary>Özeti alır; veritabanı/fiyat hatasında sohbet durmaz, özetsiz devam edilir.</summary>
    private async Task<string?> OzetAlAsync(CancellationToken iptal)
    {
        try
        {
            string? ozet = await _portfoyOzetiKaynagi!(iptal);
            SonOzetHatasi = ozet is null ? "Aktif simülasyon yok" : null;
            return ozet;
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            SonOzetHatasi = ex.Message;
            return null;
        }
    }

    /// <summary>
    /// Uygulamanın asistanını kurar: Gemini (anahtar GEMINI_API_KEY'den, model/uç nokta yapayzeka.json'dan),
    /// kullanılamazsa çevrimdışı yedek. Arayüz yalnızca bu metodu çağırır.
    /// </summary>
    /// <param name="komisyonOrani">Emir motorunun oranı; talimatta ve yedek cevapta aynı oran anlatılır.</param>
    /// <param name="portfoyOzetiKaynagi">Aktif simülasyonun özeti (portföy soruları için); bkz. kurucu.</param>
    public static AsistanServisi Kur(HttpClient http, decimal komisyonOrani,
        Func<CancellationToken, Task<string?>>? portfoyOzetiKaynagi = null)
    {
        var yedek = new SahteYapayZekaServisi(komisyonOrani);
        var ayarlar = GeminiAyarlari.Oku(out string? ayarHatasi);
        var gemini = new GeminiServisi(http, GeminiServisi.AnahtariOku(), ayarlar, yedek, ayarHatasi);
        return new AsistanServisi(gemini, SistemTalimati.Olustur(komisyonOrani), portfoyOzetiKaynagi);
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
