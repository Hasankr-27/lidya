using Lidya.Business.Gorunum;
using Lidya.Business.Sirket;
using Lidya.Domain.Exceptions;

namespace Lidya.Business.YapayZeka;

/// <summary>
/// Asistan sohbetini yönetir; arayüz yalnızca bu sınıfı çağırır (iş mantığı arayüze yazılmaz).
///   - Soruyu doğrular (boş veya çok uzun olamaz).
///   - Modele tüm geçmişi değil, yalnızca son <see cref="BaglamMesajSayisi"/> mesajı bağlam olarak gönderir.
///   - Soru portföyle ilgiliyse (NiyetSiniflandirici) aktif simülasyonun özetini sistem talimatının sonuna ekler.
///     Risk sorusunda ("Portföyümde risk nerede yoğunlaşıyor?") özete risk dağılımı da eklenir ve cevapla birlikte
///     arayüze verilir (grafik kartı); modelin cevabı aynı rakamları kullanmıyorsa koddan özet gösterilir.
///   - Soru bir varlık için tavsiye/değerlendirme istiyorsa ("AAPL alayım mı?") o varlığın özetini ekler;
///     birden fazla varlık geçiyorsa en fazla <see cref="NiyetSiniflandirici.EnFazlaVarlik"/> tanesini.
///   - Soru sembol belirtmeden tavsiye ya da piyasa hareketi istiyorsa ("Ne alayım?", "Bugün öne çıkanlar")
///     tüm kataloğun piyasa görünümünü (PiyasaGorunumuUreticisi) ekler.
///   - Emir cümlesi ("AAPL'yi 340 dolardan 5 adet al") DogalDilEmirServisi'ne gider: cevap onaylanacak bir emir
///     taslağı ya da netleştirme sorusudur. Emir asistan tarafından ASLA kaydedilmez.
///   - İptal cümlesi ("THYAO emrimi iptal et") EmirIptalServisi'ne gider: cevap, eşleşen bekleyen emirleri listeleyen
///     bir iptal taslağıdır. Emir asistan tarafından ASLA iptal edilmez; kullanıcı karttaki "İptal et"e basar.
///   - Genel bilgi sorusunda hiçbir veri eklenmez (gereksiz veri ve token yok).
///   - Sohbet geçmişini BELLEKTE tutar; veritabanına yazmaz. Uygulama kapanınca sohbet silinir.
/// Hangi yapay zeka servisiyle konuştuğunu bilmez: IYapayZekaServisi (Gemini ya da çevrimdışı yedek) dışarıdan verilir.
/// </summary>
public sealed class AsistanServisi
{
    /// <summary>Modele bağlam olarak gönderilen en fazla mesaj sayısı.</summary>
    public const int BaglamMesajSayisi = 10;

    /// <summary>Bir sorunun en fazla karakter sayısı.</summary>
    public const int EnUzunSoru = 1000;

    /// <summary>Durum bildirimleri (arayüzdeki "veriler getiriliyor..." göstergesi için).</summary>
    public const string DurumVerilerGetiriliyor = "Veriler getiriliyor";
    public const string DurumYaziyor = "Asistan yazıyor";
    public const string DurumTaslakHazirlaniyor = "Emir taslağı hazırlanıyor";
    public const string DurumIptalHazirlaniyor = "Bekleyen emirler aranıyor";

    /// <summary>Özet alınamadığında talimata eklenen not: model sayı uydurmasın.</summary>
    public const string OzetYokNotu =
        "Kullanıcı portföyünü sordu ama portföy özeti şu an alınamadı. Portföy hakkında sayı verme; " +
        "verilere şu an ulaşılamadığını söyle.";

    /// <summary>Varlık özeti alınamadığında talimata eklenen not.</summary>
    public static string VarlikOzetYokNotu(string sembol) =>
        $"Kullanıcı {sembol} hakkında soru sordu ama {sembol} için veriler şu an alınamadı. {sembol} hakkında sayı verme; " +
        "bu verilere şu an ulaşamadığını söyle.";

    /// <summary>Piyasa görünümü alınamadığında talimata eklenen not.</summary>
    public const string PiyasaOzetYokNotu =
        "Kullanıcı sembol belirtmeden tavsiye ya da piyasa hareketlerini sordu ama piyasa görünümü şu an alınamadı. " +
        "Hiçbir varlık için sayı verme; tek cümlede tavsiye vermediğini söyle, verilere şu an ulaşamadığını belirt ve " +
        "hangi varlığı incelemek istediğini sor.";

    private readonly IYapayZekaServisi _servis;
    private readonly string _sistemTalimati;
    private readonly Func<CancellationToken, Task<string?>>? _portfoyOzetiKaynagi;
    private readonly Func<VarlikOzetiIstegi, CancellationToken, Task<VarlikDegerlendirmesi?>>? _varlikOzetiKaynagi;
    private readonly Func<CancellationToken, Task<string?>>? _piyasaGorunumuKaynagi;
    private readonly DogalDilEmirServisi? _emirTaslaklari;
    private readonly Func<CancellationToken, Task<PortfoyRiskDegerlendirmesi?>>? _riskKaynagi;
    private readonly EmirIptalServisi? _emirIptalleri;
    private readonly List<SohbetMesaji> _gecmis = new();

    /// <summary>Sohbet her sıfırlandığında artar; soru sorulurken alınır, cevap gelince karşılaştırılır.</summary>
    private int _sohbetNo;

    /// <param name="portfoyOzetiKaynagi">
    /// Aktif simülasyonun özet metnini veren fonksiyon (bkz. PortfoyOzetiUreticisi). Yalnızca portföy sorusunda çağrılır;
    /// null dönerse (ör. henüz simülasyon açılmadı) özet eklenmez. Verilmezse asistan yalnızca genel bilgi verir.
    /// </param>
    /// <param name="varlikOzetiKaynagi">
    /// Bir varlığın özetini veren fonksiyon (bkz. VarlikOzetiUreticisi). Yalnızca tavsiye/değerlendirme sorusunda,
    /// mesajda geçen her varlık için (en fazla iki) çağrılır; null dönerse "veriye ulaşılamadı" notu eklenir.
    /// </param>
    /// <param name="piyasaGorunumuKaynagi">
    /// Tüm kataloğun piyasa görünümünü veren fonksiyon (bkz. PiyasaGorunumuUreticisi). Yalnızca sembolsüz tavsiye ve
    /// piyasa hareketi sorularında çağrılır; null dönerse ya da verilmezse "veriye ulaşılamadı" notu eklenir.
    /// </param>
    /// <param name="emirTaslaklari">
    /// Doğal dille emir ("AAPL'yi 340 dolardan 5 adet al"): verilirse emir cümleleri sohbete değil, bu servise gider ve
    /// cevap onaylanacak bir taslak (ya da soru) olur. Verilmezse emir cümleleri sıradan soru gibi cevaplanır.
    /// </param>
    /// <param name="riskKaynagi">
    /// Risk sorusu ("Portföyümde risk nerede yoğunlaşıyor?"): portföy özeti + risk dağılımı, aynı anlık özetten
    /// (bkz. PortfoyOzetiUreticisi.RiskIleUretAsync). Verilirse bu soruda portföy özeti yerine bu kullanılır ve cevaba
    /// grafik kartı için RiskDagilimi eklenir. Verilmezse risk sorusu sıradan portföy sorusu gibi cevaplanır.
    /// </param>
    /// <param name="emirIptalleri">
    /// Emir iptali ("THYAO emrimi iptal et"): verilirse iptal cümleleri bu servise gider ve cevap eşleşen bekleyen
    /// emirlerin listesi (iptal kartı) olur. Asistan hiçbir emri kendisi iptal etmez.
    /// </param>
    public AsistanServisi(IYapayZekaServisi servis, string sistemTalimati,
        Func<CancellationToken, Task<string?>>? portfoyOzetiKaynagi = null,
        Func<VarlikOzetiIstegi, CancellationToken, Task<VarlikDegerlendirmesi?>>? varlikOzetiKaynagi = null,
        Func<CancellationToken, Task<string?>>? piyasaGorunumuKaynagi = null,
        DogalDilEmirServisi? emirTaslaklari = null,
        Func<CancellationToken, Task<PortfoyRiskDegerlendirmesi?>>? riskKaynagi = null,
        EmirIptalServisi? emirIptalleri = null)
    {
        _riskKaynagi = riskKaynagi;
        _emirIptalleri = emirIptalleri;
        _servis = servis;
        _sistemTalimati = sistemTalimati;
        _portfoyOzetiKaynagi = portfoyOzetiKaynagi;
        _varlikOzetiKaynagi = varlikOzetiKaynagi;
        _piyasaGorunumuKaynagi = piyasaGorunumuKaynagi;
        _emirTaslaklari = emirTaslaklari;
    }

    /// <summary>Tüm sohbet (en eskiden yeniye). Dışarıdan değiştirilemez.</summary>
    public IReadOnlyList<SohbetMesaji> Gecmis => _gecmis;

    /// <summary>Son cevabı veren servis: "Gemini" veya "Çevrimdışı yedek".</summary>
    public string AktifKaynak => _servis.AktifKaynak;

    /// <summary>Kullanılan servis (örn. GeminiServisi ise son hatayı göstermek için).</summary>
    public IYapayZekaServisi Servis => _servis;

    /// <summary>Gemini ile çalışılıyorsa en son yedeğe düşme nedeni; Gemini cevap veriyorsa ya da servis başkaysa null.</summary>
    public YedekNedeni? YedekNedeni => (_servis as GeminiServisi)?.SonNeden;

    /// <summary>
    /// Arayüzdeki "Yeniden dene" düğmesi: Gemini'ye yeniden bağlanmayı dener (bkz. GeminiServisi.YenidenDeneAsync).
    /// Servis Gemini değilse denenecek bir şey yoktur, false döner.
    /// </summary>
    public Task<bool> YenidenDeneAsync(CancellationToken iptal = default) =>
        _servis is GeminiServisi gemini ? gemini.YenidenDeneAsync(iptal) : Task.FromResult(false);

    /// <summary>Son sorunun niyeti.</summary>
    public SoruNiyeti SonNiyet { get; private set; }

    /// <summary>Son soruda bir özet (portföy ya da varlık) alınamadıysa nedeni; alındıysa null.</summary>
    public string? SonOzetHatasi { get; private set; }

    /// <summary>
    /// Soruyu sorar, cevabı geçmişe ekleyip döndürür. Soru ile cevap geçmişe birlikte eklenir;
    /// istek iptal edilirse geçmiş değişmez.
    /// </summary>
    /// <param name="durum">
    /// İsteğe bağlı ilerleme bildirimi: veri gerekiyorsa önce <see cref="DurumVerilerGetiriliyor"/>,
    /// model çağrılırken <see cref="DurumYaziyor"/>. Arayüz bununla bekleme balonunun yazısını değiştirir.
    /// </param>
    /// <exception cref="GecersizSoruException">Soru boş veya çok uzun.</exception>
    /// <exception cref="SohbetSifirlandiException">Cevap beklenirken sohbet sıfırlandı (ör. simülasyon değişti).</exception>
    public async Task<SohbetMesaji> SorAsync(string soru, CancellationToken iptal = default, IProgress<string>? durum = null)
    {
        soru = Dogrula(soru);
        int sohbetNo = _sohbetNo;   // cevap gelene kadar sohbet sıfırlanırsa cevap geçmişe eklenmez

        SonNiyet = NiyetSiniflandirici.Siniflandir(soru);
        SonOzetHatasi = null;

        // İptal cümlesi: eşleşen bekleyen emirler listelenir, HİÇBİRİ İPTAL EDİLMEZ (kullanıcı kartta onaylar).
        if (SonNiyet == SoruNiyeti.EmirIptali && _emirIptalleri is not null)
        {
            durum?.Report(DurumIptalHazirlaniyor);
            var taslak = await _emirIptalleri.TaslakHazirlaAsync(soru, iptal);
            var iptalMesaji = SohbetMesaji.Asistandan(taslak.Metin, EmirIptalServisi.Kaynak) with { IptalTaslagi = taslak };
            GecmiseEkle(sohbetNo, soru, iptalMesaji);
            return iptalMesaji;
        }

        // Emir cümlesi: taslak hazırlanır, KAYDEDİLMEZ. Cevap ya onay bekleyen taslak ya da netleştirme sorusudur.
        if (SonNiyet == SoruNiyeti.Emir && _emirTaslaklari is not null)
        {
            durum?.Report(DurumTaslakHazirlaniyor);
            var sonuc = await _emirTaslaklari.TaslakOlusturAsync(soru, iptal);
            var taslakMesaji = SohbetMesaji.Asistandan(sonuc.Metin, _emirTaslaklari.AktifKaynak) with { EmirTaslagi = sonuc };
            GecmiseEkle(sohbetNo, soru, taslakMesaji);
            return taslakMesaji;
        }
        bool portfoyIfadesi = NiyetSiniflandirici.PortfoyIfadesiVarMi(soru);
        bool riskIstendi = portfoyIfadesi && _riskKaynagi is not null && NiyetSiniflandirici.RiskSorusuMu(soru);
        bool portfoyIstendi = riskIstendi || (portfoyIfadesi && _portfoyOzetiKaynagi is not null);
        var semboller = SonNiyet == SoruNiyeti.Varlik
            ? NiyetSiniflandirici.SembolleriBul(soru).Take(NiyetSiniflandirici.EnFazlaVarlik).ToList()
            : [];

        bool piyasaIstendi = SonNiyet == SoruNiyeti.Piyasa;

        if (portfoyIstendi || semboller.Count > 0 || piyasaIstendi)
            durum?.Report(DurumVerilerGetiriliyor);

        var ekler = new List<string>();
        bool portfoyEklendi = false;
        PortfoyRiskDegerlendirmesi? risk = null;
        if (riskIstendi)
        {
            // Risk sorusu: portföy özeti ve risk dağılımı aynı anlık özetten; grafik ve metin aynı rakamları kullanır.
            risk = await RiskAlAsync(iptal);
            portfoyEklendi = risk is not null;
            ekler.Add(risk?.Metin ?? OzetYokNotu);
        }
        else if (portfoyIstendi)
        {
            string? ozet = await PortfoyOzetiAlAsync(iptal);
            portfoyEklendi = ozet is not null;
            ekler.Add(ozet ?? OzetYokNotu);
        }

        bool piyasaEklendi = false;
        if (piyasaIstendi)
        {
            string? ozet = await PiyasaGorunumuAlAsync(iptal);
            piyasaEklendi = ozet is not null;
            ekler.Add(ozet ?? PiyasaOzetYokNotu);
        }

        var varliklar = new List<string>();
        var haberler = new List<HaberBasligi>();
        var kartlar = new List<GorunumKarti>();
        var haberNotlari = new List<string>();
        decimal? adet = NiyetSiniflandirici.AdetBul(soru);
        foreach (string sembol in semboller)
        {
            var ozet = await VarlikOzetiAlAsync(new VarlikOzetiIstegi(sembol, adet), iptal);
            if (ozet is null)
            {
                ekler.Add(VarlikOzetYokNotu(sembol));
                continue;
            }
            varliklar.Add(sembol);
            ekler.Add(ozet.Metin);
            haberler.AddRange(ozet.Haberler ?? []);
            if (ozet.HaberNotu is { } not)
                haberNotlari.Add($"{sembol}: {not}");
            if (ozet.Kart is not null)
                kartlar.Add(ozet.Kart);
        }

        string talimat = string.Join(Environment.NewLine + Environment.NewLine, ekler.Prepend(_sistemTalimati));

        durum?.Report(DurumYaziyor);
        string cevap = await _servis.CevapUretAsync(talimat, BaglamMesajlari(), soru, iptal);
        string kaynak = _servis.AktifKaynak;
        if (risk is not null)
            (cevap, kaynak) = RiskCevabiniDenetle(cevap, kaynak, risk);

        var cevapMesaji = SohbetMesaji.Asistandan(cevap, kaynak, portfoyEklendi) with
        {
            Varliklar = varliklar, Haberler = haberler, Kartlar = kartlar, PiyasaVerisiKullanildi = piyasaEklendi,
            HaberNotlari = haberNotlari, Risk = risk?.Risk,
        };
        GecmiseEkle(sohbetNo, soru, cevapMesaji);
        return cevapMesaji;
    }

    /// <summary>
    /// Soru ile cevabı geçmişe birlikte ekler. Soru sorulduktan sonra sohbet sıfırlandıysa (simülasyon değişti) cevap
    /// eski simülasyona aittir: geçmişe eklenmez, çağıran tarafa da SohbetSifirlandiException ile bildirilir.
    /// </summary>
    private void GecmiseEkle(int sohbetNo, string soru, SohbetMesaji cevap)
    {
        if (sohbetNo != _sohbetNo)
            throw new SohbetSifirlandiException();
        _gecmis.Add(SohbetMesaji.Kullanicidan(soru));
        _gecmis.Add(cevap);
    }

    /// <summary>
    /// "Seçili varlığı değerlendir" düğmesi: o varlık için özet, haber ve analist görünümünü tek seferde ister.
    /// Sıradan bir değerlendirme sorusu gibi işlenir, böylece aynı kurallar (tek cümle, veriler) geçerlidir.
    /// </summary>
    public Task<SohbetMesaji> VarlikDegerlendirAsync(string sembol, CancellationToken iptal = default, IProgress<string>? durum = null) =>
        SorAsync(DegerlendirmeSorusu(sembol), iptal, durum);

    /// <summary>Düğmenin sohbete yazdığı soru.</summary>
    public static string DegerlendirmeSorusu(string sembol) =>
        $"{sembol.Trim().ToUpperInvariant()} için güncel verileri, haberleri ve analist görünümünü değerlendirir misin?";

    /// <summary>Özeti alır; veritabanı/fiyat hatasında sohbet durmaz, özetsiz devam edilir.</summary>
    private async Task<string?> PortfoyOzetiAlAsync(CancellationToken iptal)
    {
        try
        {
            string? ozet = await _portfoyOzetiKaynagi!(iptal);
            if (ozet is null)
                HataEkle("Aktif simülasyon yok");
            return ozet;
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            HataEkle(ex.Message);
            return null;
        }
    }

    /// <summary>Risk dağılımını alır; hata olursa null (grafik çizilmez, asistan "ulaşılamadı" der).</summary>
    private async Task<PortfoyRiskDegerlendirmesi?> RiskAlAsync(CancellationToken iptal)
    {
        try
        {
            var risk = await _riskKaynagi!(iptal);
            if (risk is null)
                HataEkle("Aktif simülasyon yok");
            return risk;
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            HataEkle(ex.Message);
            return null;
        }
    }

    /// <summary>Modelin cevabındaki rakamlar grafikle uyuşmadığında ya da tavsiye içerdiğinde başa eklenen cümle.</summary>
    public const string RiskCevabiDegistirildiNotu =
        "Asistanın yorumu grafikteki rakamlarla birebir uyuşmadığı ya da tavsiye içerdiği için gösterilmedi; rakamlar şöyle:";

    /// <summary>
    /// Risk cevabının grafikle aynı rakamları kullandığını ve tavsiye içermediğini garanti eder:
    ///   - Çevrimdışı yedekten geldiyse: koddan yazılmış özet (grafik yine görünür).
    ///   - Modelin cevabında verilmeyen bir yüzde ya da "azaltmalısın" gibi bir tavsiye varsa: koddan özet + kısa not.
    ///   - Aksi hâlde modelin yorumu olduğu gibi kalır.
    /// </summary>
    public static (string Cevap, string Kaynak) RiskCevabiniDenetle(string cevap, string kaynak, PortfoyRiskDegerlendirmesi risk)
    {
        if (kaynak == SahteYapayZekaServisi.Ad)
            return (RiskDagilimiMetni.CevrimdisiOzet(risk.Risk), kaynak);
        if (!RiskDagilimiMetni.YuzdelerUyumluMu(cevap, risk.Metin) || RiskDagilimiMetni.TavsiyeIceriyorMu(cevap))
            return (RiskDagilimiMetni.CevrimdisiOzet(risk.Risk, RiskCevabiDegistirildiNotu), RiskDagilimiMetni.KodOzetiKaynagi);
        return (cevap, kaynak);
    }

    /// <summary>Piyasa görünümünü alır; kaynak yoksa ya da hata olursa null (asistan "ulaşılamadı" der).</summary>
    private async Task<string?> PiyasaGorunumuAlAsync(CancellationToken iptal)
    {
        if (_piyasaGorunumuKaynagi is null)
        {
            HataEkle("Piyasa görünümü kaynağı yok");
            return null;
        }
        try
        {
            string? ozet = await _piyasaGorunumuKaynagi(iptal);
            if (ozet is null)
                HataEkle("Piyasa görünümü alınamadı");
            return ozet;
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            HataEkle(ex.Message);
            return null;
        }
    }

    /// <summary>Varlık özetini alır; kaynak yoksa ya da hata olursa null (asistan "ulaşılamadı" der).</summary>
    private async Task<VarlikDegerlendirmesi?> VarlikOzetiAlAsync(VarlikOzetiIstegi istek, CancellationToken iptal)
    {
        if (_varlikOzetiKaynagi is null)
        {
            HataEkle($"{istek.Sembol}: varlık özeti kaynağı yok");
            return null;
        }
        try
        {
            var ozet = await _varlikOzetiKaynagi(istek, iptal);
            if (ozet is null)
                HataEkle($"{istek.Sembol}: aktif simülasyon yok");
            return ozet;
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            HataEkle($"{istek.Sembol}: {ex.Message}");
            return null;
        }
    }

    private void HataEkle(string hata) => SonOzetHatasi = SonOzetHatasi is null ? hata : SonOzetHatasi + "; " + hata;

    /// <summary>
    /// Uygulamanın asistanını kurar: Gemini (anahtar GEMINI_API_KEY'den, model/uç nokta yapayzeka.json'dan),
    /// kullanılamazsa çevrimdışı yedek. Arayüz yalnızca bu metodu çağırır.
    /// </summary>
    /// <param name="komisyonOrani">Emir motorunun oranı; talimatta ve yedek cevapta aynı oran anlatılır.</param>
    /// <param name="portfoyOzetiKaynagi">Aktif simülasyonun özeti (portföy soruları için); bkz. kurucu.</param>
    /// <param name="varlikOzetiKaynagi">Bir varlığın özeti (tavsiye/değerlendirme soruları için); bkz. kurucu.</param>
    /// <param name="gunluk">Yedeğe düşme nedenlerinin yazılacağı uygulama günlüğü (isteğe bağlı).</param>
    /// <param name="piyasaGorunumuKaynagi">Tüm kataloğun piyasa görünümü (sembolsüz tavsiye soruları için); bkz. kurucu.</param>
    /// <param name="emirOrtamiKaynagi">Doğal dille emir için aktif simülasyonun ortamı (taslak + tahmin, kayıt yok).</param>
    /// <param name="riskKaynagi">Risk sorusu için portföy özeti + risk dağılımı (grafik kartı); bkz. kurucu.</param>
    /// <param name="iptalOrtamiKaynagi">Emir iptali için aktif simülasyonun emirleri (iptal kartı; iptal yok).</param>
    public static AsistanServisi Kur(HttpClient http, decimal komisyonOrani,
        Func<CancellationToken, Task<string?>>? portfoyOzetiKaynagi = null,
        Func<VarlikOzetiIstegi, CancellationToken, Task<VarlikDegerlendirmesi?>>? varlikOzetiKaynagi = null,
        Gunluk.IUygulamaGunlugu? gunluk = null,
        Func<CancellationToken, Task<string?>>? piyasaGorunumuKaynagi = null,
        Func<CancellationToken, Task<EmirOrtami?>>? emirOrtamiKaynagi = null,
        Func<CancellationToken, Task<PortfoyRiskDegerlendirmesi?>>? riskKaynagi = null,
        Func<CancellationToken, Task<IptalOrtami?>>? iptalOrtamiKaynagi = null)
    {
        var yedek = new SahteYapayZekaServisi(komisyonOrani);
        var ayarlar = GeminiAyarlari.Oku(out string? ayarHatasi);
        var gemini = new GeminiServisi(http, GeminiServisi.AnahtariOku(), ayarlar, yedek, ayarHatasi,
            gunluk: gunluk, anahtarKaynagi: GeminiServisi.AnahtariOku);
        var emirTaslaklari = emirOrtamiKaynagi is null ? null : new DogalDilEmirServisi(gemini, emirOrtamiKaynagi);
        return new AsistanServisi(gemini, SistemTalimati.Olustur(komisyonOrani), portfoyOzetiKaynagi, varlikOzetiKaynagi,
            piyasaGorunumuKaynagi, emirTaslaklari, riskKaynagi,
            iptalOrtamiKaynagi is null ? null : new EmirIptalServisi(iptalOrtamiKaynagi));
    }

    /// <summary>Modele gönderilecek bağlam: geçmişin son 10 mesajı (kopyası).</summary>
    public List<SohbetMesaji> BaglamMesajlari() => _gecmis.TakeLast(BaglamMesajSayisi).ToList();

    /// <summary>
    /// Sohbeti siler (yalnızca bellekteki geçmiş). Bir sonraki soruda modele hiç eski mesaj gitmez. O an cevabı
    /// beklenen bir soru varsa, cevabı geldiğinde geçmişe eklenmez (bkz. GecmiseEkle).
    /// </summary>
    public void Temizle()
    {
        _gecmis.Clear();
        _sohbetNo++;
    }

    /// <summary>
    /// Aktif simülasyon değişti (geçiş, yeni simülasyon ya da açık simülasyonun silinmesi): eski sohbetteki portföy
    /// rakamları ve emir taslakları başka bir hesaba ait olduğundan Gemini'ye giden geçmiş sıfırlanır.
    /// </summary>
    public void SimulasyonDegisti() => Temizle();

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
