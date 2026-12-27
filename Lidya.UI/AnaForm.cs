using System.Globalization;
using System.IO;
using System.Net.Http;
using DevExpress.Utils;
using DevExpress.XtraCharts;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using Lidya.Business.Fiyat;
using Lidya.Business.Gecmis;
using Lidya.Business.Gunluk;
using Lidya.Business.Kur;
using Lidya.Business.Motor;
using Lidya.Business.Portfoy;
using Lidya.Business.Rapor;
using Lidya.Business.Servisler;
using Lidya.Business.YapayZeka;
using Lidya.Domain.Emirler;
using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;
using Lidya.UI.Sunum;

namespace Lidya.UI
{
    /// <summary>
    /// Ana pencere. İş mantığı içermez: veriyi Business katmanından alır, Sunum dönüştürücüsüyle
    /// satırlara çevirip grid'lere bağlar; emir formundan gelen girdiyi doğrulayıp servise iletir.
    ///
    /// Donmama kuralı: veritabanı ve fiyat işleri Task.Run ile arka planda yapılır, "await" sonrası
    /// UI thread'ine dönülür ve kontroller SADECE orada güncellenir. Arka plan kodu hiçbir kontrole dokunmaz.
    /// </summary>
    public partial class AnaForm : XtraForm, ISimulasyonIslemleri
    {
        private const string EmirTuruPiyasa = "Piyasa";
        private const string EmirTuruLimit = "Limit";
        private const string EmirTuruStop = "Stop";

        // Emir formunda miktar nasıl girilir: adet ya da hesap para biriminde tutar.
        private const string MiktarAdet = "Adet";
        private const string MiktarTutar = "Tutar";

        // Fiyat grafiğinin zaman aralığı.
        private const string GrafikAraligi24Saat = "24saat";
        private const string GrafikAraligi30Gun = "30gun";
        private const string GrafikAraligiAlimdanBeri = "alimdanberi";

        /// <summary>Form kapanırken arka plandaki geçmiş doldurmayı durdurur.</summary>
        private readonly CancellationTokenSource _kapanis = new();

        /// <summary>Emir motoruna verilen komisyon oranı (binde 1); önizleme de aynı oranla hesaplar.</summary>
        private const decimal KomisyonOrani = 0.001m;


        private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        // Renkler temadan (koyu zeminde okunur, açık tonlar); bkz. Sunum/Tema.cs
        private static Color KarRengi => Tema.Kar;
        private static Color ZararRengi => Tema.Zarar;
        private static readonly Font KalinSatirYazisi = new("Segoe UI", 11f, FontStyle.Bold);   // grid hücre yazısıyla aynı boy

        // ---- Business katmanı nesneleri (ConsoleDemo ile aynı kurulum) ----
        // Kaynakların kurulumu Business katmanında (VeriKaynaklari): ABD → Finnhub, Döviz → TCMB, BIST → simülasyon.
        // Gerçek kaynaklarda gün içi hareket simüle edilir; hata olursa o varlık simülasyona düşer.
        private readonly HttpClient _http = HttpIstemcisi.Olustur();   // tek, paylaşılan istemci; yanıt boyutu sınırlı
        private readonly BaslangicFiyatlari _baslangicFiyatlari;   // baslangic-fiyatlari.json (BIST)
        private readonly SimuleFiyatSaglayici _piyasa;   // oynaklık ve tur süresi: OynaklikAyarlari (bkz. kurucu)
        private readonly GunlukKurServisiTemel _gunlukKur;
        private readonly YedekliKurServisi _kurServisi;
        private readonly BilesikFiyatSaglayici _fiyatlar;
        private readonly EmirMotoru _motor;
        private readonly PortfoyHesaplayici _hesaplayici;
        private readonly AsistanPaneli _asistanPaneli;
        private readonly PortfoyOzetiUreticisi _ozetUreticisi;
        private readonly VarlikOzetiUreticisi _varlikOzetiUreticisi;
        private readonly PiyasaGorunumuUreticisi _piyasaGorunumuUreticisi;

        /// <summary>Veritabanı oturumu; form açılınca kurulur, kapanınca bırakılır.</summary>
        private LidyaOturumu? _oturum;
        private int _hesapId;
        private ParaBirimi _hesapParaBirimi = ParaBirimi.TRY;

        /// <summary>Emir formunu son dolduran asistan taslak kartı; emir verilince ya da yeni taslak gelince güncellenir.</summary>
        private EmirTaslagiKarti? _formdakiTaslak;

        // ---- Canlı hissiyat: değişim yönü ve satır vurgusu (yalnızca UI thread'inde kullanılır) ----
        private readonly SatirVurgusu _vurgu = new();

        /// <summary>Grafik verisi (son 100 nokta), yalnızca bellekte.</summary>
        private readonly GrafikGecmisi _grafik = new(noktaSayisi: 100);
        private readonly Dictionary<string, decimal> _ekrandakiFiyatlar = new();   // son çizilen fiyatlar
        private List<VarlikSatiri> _tumVarliklar = new();                        // grafik varlık seçicisinin kaynağı
        private HashSet<string> _portfoySembolleri = new(StringComparer.OrdinalIgnoreCase);   // açık pozisyonlar
        private Dictionary<string, PozisyonSatiri> _pozisyonSatirlari = new(StringComparer.OrdinalIgnoreCase);   // "Seçili varlık" kartı için
        private List<GrafikSeviyesi> _seviyeler = new();
        private List<IslemSatiri> _islemSatirlari = new();                         // maliyet ve bekleyen emir çizgileri
        private decimal? _oncekiPortfoyDegeri;
        private decimal? _oncekiKarZarar;
        private int _portfoyYonu;    // +1 son değişim artış, -1 düşüş, 0 henüz değişmedi
        private int _karZararYonu;

        /// <summary>Son ekran tazelemesindeki nakit; emir önizlemesi "işlem sonrası nakit"i bundan hesaplar.</summary>
        private decimal _sonNakit;

        /// <summary>Her varlıkta satılabilir adet (pozisyon − bekleyen satışlar); Business hesaplar, önizleme gösterir.</summary>
        private IReadOnlyDictionary<string, SatilabilirAdet> _satilabilir = new Dictionary<string, SatilabilirAdet>();

        /// <summary>
        /// Veritabanı bağlamı (DbContext) aynı anda iki iş tarafından kullanılamaz. Açılış, fiyat akışı turu ve
        /// emir verme bu kilidi alır; böylece biri bitmeden diğeri başlamaz.
        /// </summary>
        private readonly SemaphoreSlim _kilit = new(1, 1);

        // Varlıklar sekmesindeki "Değişim" kolonu için: son ve bir önceki akış turundaki fiyatlar.
        private readonly Dictionary<string, decimal> _sonFiyatlar = new();
        private readonly Dictionary<string, decimal> _oncekiFiyatlar = new();

        /// <summary>Exe'nin yanındaki portfoysim.log: asistanın ve fiyat kaynaklarının yedeğe düşmesi, aykırı fiyatlar.</summary>
        private readonly DosyaGunlugu _uygulamaGunlugu = new();

        /// <summary>Aykırı fiyat eşiği (varsayılan %10; PORTFOYSIM_AYKIRI_ESIK ortam değişkeniyle değiştirilebilir).</summary>
        private readonly AykiriFiyatAyarlari _aykiriAyarlar = AykiriFiyatAyarlari.OrtamdanOku();

        /// <summary>Veritabanı dosyası exe'nin yanında durur; uygulama nereden başlatılırsa başlatılsın aynı dosya kullanılır.</summary>
        private static string VeritabaniYolu => Path.Combine(AppContext.BaseDirectory, "portfoysim.db");

        /// <summary>Arka planda hazırlanıp UI thread'inde ekrana basılan veri paketi.</summary>
        private sealed record EkranVerisi(
            PortfoyOzeti Ozet,
            List<PozisyonSatiri> Pozisyonlar,
            List<EmirSatiri> Emirler,
            List<IslemSatiri> Islemler,
            List<VarlikSatiri> Varliklar,
            List<GrafikSeviyesi> Seviyeler,
            IReadOnlyList<FiyatKaydi> YeniFiyatKayitlari,
            int BekleyenEmirSayisi,
            string KaynakMetni,
            string KaynakAyrintisi,
            IReadOnlyDictionary<string, SatilabilirAdet> Satilabilir);

        public AnaForm()
        {

            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);

            InitializeComponent();

            // Her akış turu (3 sn) varsayılan olarak 3 saniyelik piyasa zamanıdır (gerçek zaman); PORTFOYSIM_TUR_DAKIKASI ile hızlanır.
            // Bant sınırına sabitlenen fiyatlar portfoysim.log'a yazılır.
            // BIST başlangıç fiyatları exe'nin yanındaki baslangic-fiyatlari.json'dan gelir (yoksa/bozuksa gömülü değerler).
            // Simülasyonun referansı ve ±bandı bu fiyatlara göre hesaplanır.
            _baslangicFiyatlari = BaslangicFiyatlariDosyasi.Oku(gunluk: _uygulamaGunlugu);
            _piyasa = new SimuleFiyatSaglayici(ayarlar: OynaklikAyarlari.OrtamdanOku(),
                baslangicFiyatlari: _baslangicFiyatlari.Fiyatlar, gunluk: _uygulamaGunlugu);

            var kaynaklar = VeriKaynaklari.Kur(_http, _piyasa, VeritabaniKurOnbellegi.DosyaIle(VeritabaniYolu),
                FinnhubFiyatSaglayici.AnahtariOku(),   // anahtar yoksa ABD hisseleri sessizce simülasyondan gelir
                kapaliUclar: VeritabaniKapaliUcKaydi.DosyaIle(VeritabaniYolu),   // planda kapalı uçlar her açılışta denenmez
                aykiriAyarlar: _aykiriAyarlar, gunluk: _uygulamaGunlugu);   // aykırı fiyat koruması; olaylar portfoysim.log'a
            _gunlukKur = kaynaklar.GunlukKur;
            _kurServisi = kaynaklar.KurServisi;
            _fiyatlar = kaynaklar.Fiyatlar;
            _motor = new EmirMotoru(_fiyatlar, _kurServisi, komisyonOrani: KomisyonOrani);
            _hesaplayici = new PortfoyHesaplayici(_fiyatlar, _kurServisi);

            // Asistan: Gemini (GEMINI_API_KEY tanımlıysa), olmazsa çevrimdışı yedek. Komisyon oranı emir motoruyla aynı.
            // Yedeğe düşme nedenleri exe'nin yanındaki portfoysim.log dosyasına zaman damgasıyla yazılır.
            // Portföy sorularında yalnızca AKTİF simülasyonun özeti gönderilir (bkz. PortfoyOzetiAlAsync).
            // Tavsiye/değerlendirme sorularında ayrıca o varlığın özeti (ABD hisselerinde Finnhub haber/analist verisiyle).
            // Sembolsüz tavsiye sorularında ("Ne alayım?") tüm kataloğun piyasa görünümü (bkz. PiyasaGorunumuAlAsync).
            _ozetUreticisi = new PortfoyOzetiUreticisi(_hesaplayici, _fiyatlar);
            _varlikOzetiUreticisi = new VarlikOzetiUreticisi(_hesaplayici, _fiyatlar, _kurServisi, KomisyonOrani, kaynaklar.SirketVerisi);
            _piyasaGorunumuUreticisi = new PiyasaGorunumuUreticisi(_hesaplayici, _fiyatlar, kaynaklar.SirketVerisi);
            // Doğal dille emir ("AAPL'yi 340 dolardan 5 adet al"): asistan taslak hazırlar, KAYDETMEZ. Onaylanırsa
            // yalnızca emir formu doldurulur (TaslagiFormaAktar); emri kullanıcı "Emir ver" ile kendisi verir.
            _asistanPaneli = new AsistanPaneli(
                AsistanServisi.Kur(_http, KomisyonOrani, PortfoyOzetiAlAsync, VarlikOzetiAlAsync, _uygulamaGunlugu,
                    piyasaGorunumuKaynagi: PiyasaGorunumuAlAsync, emirOrtamiKaynagi: EmirOrtamiAlAsync,
                    riskKaynagi: RiskAlAsync, iptalOrtamiKaynagi: IptalOrtamiAlAsync),
                seciliSembol: () => (lueVarlik.GetSelectedDataRow() as VarlikSatiri)?.Sembol,
                taslagiFormaAktar: TaslagiFormaAktar,
                iptalEt: KarttanIptalEtAsync) { Dock = DockStyle.Fill };
            tabAsistan.Controls.Add(_asistanPaneli);

            // Önizleme: formdaki her değişiklikte "kaç adet, ne kadar tutar, sonra ne kalır" yeniden hesaplanır.
            // FormDegisti: form gerçekten değiştiyse eski durum mesajı ("Emir verildi…") silinir; panelde tek güncel mesaj kalır.
            cmbEmirTuru.SelectedIndexChanged += (_, _) => { FiyatAlaniniAyarla(); FormDegisti(); };
            FiyatAlaniniAyarla();
            lueVarlik.EditValueChanged += (_, _) => { SeciliFiyatiGoster(); FormDegisti(); };
            rgMiktarTuru.SelectedIndexChanged += (_, _) => { MiktarAlaniniAyarla(); FormDegisti(); };
            rgYon.SelectedIndexChanged += (_, _) => FormDegisti();
            txtAdet.TextChanged += (_, _) => FormDegisti();
            txtFiyat.TextChanged += (_, _) => FormDegisti();
            _sonFormDurumu = FormDurumu();

            // Kâr yeşil, zarar kırmızı (grid hücrelerinde).
            gvPortfoy.RowCellStyle += (_, e) => KarZararRenklendir(gvPortfoy, e, "KarZarar", "KarZararYuzdesi", hamAlan: "KarZararSayi");
            gvVarliklar.RowCellStyle += (_, e) => KarZararRenklendir(gvVarliklar, e, "Degisim", "GuncelFiyat", hamAlan: "DegisimSayi");

            // Yatırımlarım: yön Alış yeşil / Satış kırmızı; filtre değişince özet şeridi süzülen satırlara göre.
            gvYatirimlar.RowCellStyle += (_, e) => YonRenklendir(e);
            gvYatirimlar.ColumnFilterChanged += (_, _) => IslemOzetiniGoster();

            // Fiyatı yeni değişen satır ~1 sn açık yeşil/kırmızı yanıp normale döner.
            gvVarliklar.RowStyle += (_, e) => SatiriVurgula(gvVarliklar, e);
            gvPortfoy.RowStyle += (_, e) => SatiriVurgula(gvPortfoy, e);
            tmrVurgu.Tick += (_, _) => VurguyuCiz();
            tmrDikkat.Tick += (_, _) => DikkatAdimi();

            // Grafik sekmesi: sekmeye geçince veya varlık değişince yeniden çiz.
            tabAna.SelectedPageChanged += (_, _) => GrafikleriCiz();
            lueGrafikVarlik.EditValueChanged += (_, _) => GrafikleriCiz();
            chkSadecePortfoy.CheckedChanged += (_, _) => GrafikVarlikListesiniGuncelle();

            // Pozisyona veya işleme çift tıklayınca o varlığın grafiği açılır.
            gvPortfoy.DoubleClick += (_, _) => SatirdanGrafigeGit(gvPortfoy);
            gvYatirimlar.DoubleClick += (_, _) => SatirdanGrafigeGit(gvYatirimlar);

            // Emirler: bekleyen emre sağ tık → "Emri iptal et" (Delete tuşu da aynı işi yapar).
            gvEmirler.PopupMenuShowing += EmirMenusunuGoster;
            gvEmirler.KeyDown += async (_, e) =>
            {
                if (e.KeyCode == Keys.Delete && gvEmirler.GetFocusedRow() is EmirSatiri satir)
                {
                    e.Handled = true;
                    await EmirIptalEtAsync(satir);
                }
            };

            btnEmirVer.Click += async (_, _) => await EmirVerAsync();
            btnAkis.Click += (_, _) => AkisiAcKapat();
            btnParaYatir.Click += async (_, _) => await ParaIslemiAsync(yatir: true);
            btnParaCek.Click += async (_, _) => await ParaIslemiAsync(yatir: false);
            btnYeniSimulasyon.Click += async (_, _) => await YeniSimulasyonAsync();
            btnSimulasyonlar.Click += async (_, _) => await SimulasyonlariGosterAsync();
            btnPdfRaporu.Click += async (_, _) => await PdfRaporuAlAsync();
            lueSimulasyon.EditValueChanged += async (_, _) =>
            {
                // Yalnızca kullanıcının seçimi geçiş başlatır; kodun listeyi doldururken yaptığı değişiklik değil.
                if (!_seciciDolduruluyor && lueSimulasyon.EditValue is int id && id != _hesapId)
                    await SimulasyonaGecAsync(id);
            };
            tmrAkis.Tick += async (_, _) => await AkisTuruAsync();
            rgGrafikAraligi.SelectedIndexChanged += (_, _) => GrafikleriCiz();
            FormClosing += (_, _) => { tmrAkis.Stop(); tmrVurgu.Stop(); tmrDikkat.Stop(); _kapanis.Cancel(); _asistanPaneli.IptalEt(); };

            Shown += async (_, _) => await AcilistaYukleAsync();
        }

        /// <summary>Pencere oluşunca ekranın gerçek ölçeği bilinir: en küçük boyut ona göre yeniden hesaplanır.</summary>
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            EnKucukBoyutuAyarla();
        }

        /// <summary>Pencere ölçeği farklı bir ekrana taşınınca en küçük boyut da o ekrana göre güncellenir.</summary>
        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            EnKucukBoyutuAyarla();
        }

        // ================= Açılış =================

        /// <summary>
        /// Dosyadan gelen BIST başlangıç fiyatlarını referans sıfırlaması olarak uygular (Business: FiyatGecmisiServisi).
        /// Son kayıtlı fiyattan BIST bandından (±%5) fazla farklıysa o sembolün fiyat geçmişi, veritabanı yedeklendikten
        /// sonra silinir; aykırı fiyat filtresi yeni fiyatı reddetmesin diye sıfırlanır. İşlem/pozisyon/emirlere dokunulmaz.
        /// Hata olursa uygulama yine açılır; olay portfoysim.log'a yazılır.
        /// </summary>
        private void BaslangicFiyatlariniUygula()
        {
            if (_baslangicFiyatlari.DosyadanGelenler.Count == 0)
                return;   // dosya yok/bozuk: gömülü değerler zaten eskisiyle aynı, sıfırlanacak bir şey yok
            try
            {
                string yedek = VeritabaniYolu + $".yedek-{DateTime.Now:yyyyMMdd-HHmmss}";
                var sonuc = _oturum!.FiyatGecmisi.BaslangicFiyatlariniUygula(_baslangicFiyatlari.DosyadanGelenler,
                    esik: _piyasa.Ayarlar.Bantlar[Piyasa.BIST], yedekYolu: yedek, fiyatFiltresi: _fiyatlar.AykiriFiltre);
                if (sonuc.Temizlenenler.Count > 0)
                    _uygulamaGunlugu.Yaz("Başlangıç fiyatları", $"{string.Join(", ", sonuc.Temizlenenler)}: yeni başlangıç fiyatı " +
                        $"uygulandı, {sonuc.SilinenKayit} eski geçmiş kaydı silindi (yedek: {sonuc.YedekYolu}).");
            }
            catch (Exception ex) when (ex is LidyaException or Microsoft.Data.Sqlite.SqliteException or IOException
                                           or UnauthorizedAccessException)
            {
                _uygulamaGunlugu.Yaz("Başlangıç fiyatları", $"Referans sıfırlaması yapılamadı, geçmiş korunuyor: {ex.Message}");
            }
        }

        /// <summary>
        /// Veritabanını hazırlar (migration + varlık kataloğu), günlük kurları yükler, hesap yoksa demo hesap açar.
        /// Form önce görünür, veri arkadan gelir.
        /// </summary>
        private async Task AcilistaYukleAsync()
        {
            KontrolleriEtkinlestir(false);
            BilgiYaz("Veritabanı hazırlanıyor...");
            bool yenidenDene = false;

            await _kilit.WaitAsync();
            try
            {
                var (hesap, kurUyarisi, fiyatGecmisi) = await Task.Run(async () =>
                {
                    _oturum = LidyaOturumu.DosyaIleAc(_motor, VeritabaniYolu, _uygulamaGunlugu, _aykiriAyarlar);

                    // Grafik geçmişi: 7 günden eskiler silinir, son 24 saat okunur. Bu bir kolaylık özelliği;
                    // okunamazsa uygulama yine açılır, grafik boş başlar.
                    IReadOnlyList<FiyatKaydi> gecmis = [];
                    try
                    {
                        _oturum.FiyatGecmisi.EskileriTemizle(DateTime.UtcNow);
                        // Aykırı fiyat filtresi son kayıtlı fiyatları bilsin: açılıştan sonraki ilk fiyat da denetlenir.
                        if (_fiyatlar.AykiriFiltre is { } filtre)
                            _oturum.FiyatGecmisi.FiltreyiBesle(filtre);
                        BaslangicFiyatlariniUygula();   // geçmiş okunmadan önce: uçurumlu eski kayıtlar silinsin
                        gecmis = _oturum.FiyatGecmisi.GosterimKayitlari(DateTime.UtcNow);
                    }
                    catch (Exception ex) when (ex is LidyaException or Microsoft.Data.Sqlite.SqliteException)
                    {
                        // Sessiz geç: grafik yalnızca canlı veriyle çalışır.
                    }

                    string? uyari = null;
                    try
                    {
                        await _gunlukKur.KurlariGetirAsync();   // açılışta bir istek, sonra saatte bir tazelenir
                    }
                    catch (LidyaException ex)
                    {
                        // Uygulama çalışmaya devam eder: döviz ve çeviriler simülasyondan gelir.
                        uyari = $"Gerçek kur alınamadı, döviz fiyatları simülasyondan gelecek. ({ex.Message})";
                    }

                    // Açılış onarımı: eski sürümde kaydedilmiş, her turda hata veren ("zehirli") emirler iptal edilir.
                    var onarilanlar = await _oturum.Emirler.BozukEmirleriOnarAsync();
                    if (onarilanlar.Count > 0)
                        uyari = $"{onarilanlar.Count} bozuk bekleyen emir iptal edildi (ayrıntı: Emirler sekmesi ve portfoysim.log).";

                    // En son kullanılan simülasyon açılır (diğerleri veritabanında kalır, üstteki seçiciden geçilir).
                    var son = _oturum.Hesaplar.SonKullanilaniGetir();
                    return (son is null ? null : _oturum.Hesaplar.Ac(son.Id), uyari, gecmis);
                });

                foreach (var kayit in fiyatGecmisi)
                    GrafigeKayitEkle(kayit);

                // Hiç simülasyon yoksa: ne kadarla başlayacağı kullanıcıya sorulur (sabit bir tutar yok).
                if (hesap is null)
                {
                    // Kilit bu metotta zaten tutuluyor; önerilen ad doğrudan alınır.
                    var (onerilenAd, adlar) = await AdOnerisiAlAsync();
                    if (YeniSimulasyonBilgisiSor(ilkAcilis: true, onerilenAd, adlar) is not { } bilgi)
                    {
                        Close();   // tutar girmeden simülasyon başlamaz
                        return;
                    }
                    hesap = await YeniHesapAcAsync(bilgi.Ad, bilgi.Tutar);
                }

                HesabiGoster(hesap);
                await SeciciyiTazeleAsync();
                await TumunuYenileAsync();
                BilgiYaz(kurUyarisi ?? "Hazır. Emir verebilir veya fiyat akışını başlatabilirsiniz.");
                KontrolleriEtkinlestir(true);

                // Eksik günlük geçmişi arka planda tamamla; beklenmez, arayüz hemen kullanılabilir.
                _ = GecmisiDoldurAsync();
            }
            catch (Exception ex) when (VeritabaniKurtarici.VeritabaniHatasiMi(ex))
            {
                // Veritabanı açılamazsa uygulama çökmesin; kullanıcı ne olduğunu ve ne yapabileceğini görsün.
                yenidenDene = VeritabaniHatasiniGoster(ex);
            }
            catch (Exception ex)
            {
                HataYaz($"Uygulama başlatılamadı: {ex.Message}");
            }
            finally
            {
                _kilit.Release();
            }

            // Bozuk dosya kenara alındıysa açılış yeni, boş veritabanıyla baştan yapılır.
            if (yenidenDene)
                await AcilistaYukleAsync();
        }

        /// <summary>
        /// Veritabanı açılamadığında Türkçe, yol gösteren mesajı gösterir. Dosya bozuksa "Yeni veritabanı oluştur"
        /// seçeneği sunar: eski dosya yedek adıyla kenara alınır (silinmez). Açılış yeniden denenecekse true döner.
        /// </summary>
        private bool VeritabaniHatasiniGoster(Exception ex)
        {
            string mesaj = VeritabaniKurtarici.KullaniciMesaji(ex, VeritabaniYolu);
            HataYaz("Veritabanı açılamadı. Dosya: " + VeritabaniYolu);

            if (!VeritabaniKurtarici.BozukMu(ex))
            {
                XtraMessageBox.Show(this, mesaj, "Veritabanı açılamadı", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            var cevap = XtraMessageBox.Show(this,
                mesaj + "\n\nYeni veritabanı oluşturulsun mu?\n" +
                "• Evet: eski dosya yedek adıyla aynı klasörde kenara alınır,\n" +
                "  uygulama boş bir veritabanıyla açılır.\n" +
                "• Hayır: hiçbir şey değişmez.",
                "Veritabanı açılamadı", MessageBoxButtons.YesNo, MessageBoxIcon.Error, MessageBoxDefaultButton.Button2);
            if (cevap != DialogResult.Yes)
                return false;

            try
            {
                string yedek = VeritabaniKurtarici.KenaraAl(VeritabaniYolu);
                _uygulamaGunlugu.Yaz("Veritabanı", $"Bozuk dosya kenara alındı: {Path.GetFileName(yedek)}");
                BilgiYaz($"Eski dosya {Path.GetFileName(yedek)} adıyla kenara alındı; yeni veritabanı oluşturuluyor...");
                return true;
            }
            catch (Exception tasimaHatasi) when (tasimaHatasi is IOException or UnauthorizedAccessException)
            {
                XtraMessageBox.Show(this,
                    $"Eski dosya kenara alınamadı: {tasimaHatasi.Message}\n\nUygulamayı kapatıp dosyayı kendiniz " +
                    $"yeniden adlandırın, sonra uygulamayı yeniden başlatın.\n\nDosya: {VeritabaniYolu}",
                    "Veritabanı açılamadı", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        /// <summary>
        /// Günlük fiyat geçmişini arka planda tamamlar (Business: GecmisDoldurucu): ilk açılışta son 60 iş günü,
        /// sonraki açılışlarda yalnızca eksik günler. TCMB/Finnhub istekleri aralıklı atıldığı için yarım dakika
        /// sürebilir; bu sırada arayüz kilitlenmez. Bitince yeni günler grafiğe eklenir ve grafik tazelenir.
        /// Kaynak hataları rapor günlüğüne yazılır (Grafik sekmesindeki bilgi yazısının tooltip'i).
        /// </summary>
        private async Task GecmisiDoldurAsync()
        {
            // Simüle BIST geçmişi güncel fiyattan geriye üretilir: fiyatların anlık kopyası (tazeleme ile çakışmasın diye kilitle).
            Dictionary<string, decimal> guncelFiyatlar;
            await _kilit.WaitAsync();
            try
            {
                guncelFiyatlar = new Dictionary<string, decimal>(_sonFiyatlar, StringComparer.OrdinalIgnoreCase);
            }
            finally
            {
                _kilit.Release();
            }

            lblGrafikBilgi.Text = "Fiyat geçmişi arka planda tamamlanıyor…";
            var doldurucu = GecmisDoldurucu.DosyaIle(VeritabaniYolu, _http, FinnhubFiyatSaglayici.AnahtariOku(), guncelFiyatlar);

            DoldurmaRaporu rapor;
            try
            {
                rapor = await Task.Run(() => doldurucu.DoldurAsync(_kapanis.Token));
            }
            catch (OperationCanceledException)
            {
                return;   // uygulama kapanıyor
            }
            catch (Exception ex) when (ex is LidyaException or Microsoft.Data.Sqlite.SqliteException)
            {
                if (!IsDisposed)
                    lblGrafikBilgi.Text = $"Fiyat geçmişi tamamlanamadı: {ex.Message}";
                return;
            }

            if (IsDisposed)
                return;

            foreach (var kayit in rapor.Eklenenler)
                GrafigeKayitEkle(kayit);

            lblGrafikBilgi.Text = rapor.Ozet;
            lblGrafikBilgi.ToolTip = rapor.Gunluk.Count == 0 ? rapor.Ozet : string.Join(Environment.NewLine, rapor.Gunluk);
            foreach (var satir in rapor.Gunluk)
                System.Diagnostics.Trace.WriteLine($"[Fiyat geçmişi] {satir}");   // günlük: Visual Studio Output penceresi
            GrafikleriCiz();
            SeciliFiyatiGoster();   // "Seçili varlık" kartındaki günlük değişim önceki kapanışa bakar
        }

        /// <summary>Veritabanından gelen bir fiyat kaydını türüne göre grafiğin dakikalık veya günlük serisine ekler.</summary>
        private void GrafigeKayitEkle(FiyatKaydi kayit)
        {
            if (kayit.Tur == FiyatKaydiTuru.Gunluk)
                _grafik.GunlukEkle(kayit.Varlik.Sembol, kayit.Zaman.ToLocalTime(), kayit.Fiyat, kayit.Kaynak);
            else
                _grafik.KaliciEkle(kayit.Varlik.Sembol, kayit.Zaman.ToLocalTime(), kayit.Fiyat, kayit.Kaynak);
        }

        /// <summary>
        /// Yeni simülasyon penceresi için önerilen ad ("Simülasyon N") ve kayıtlı adlar (Business: HesapServisi).
        /// Veritabanı kilidini çağıran taraf tutmalıdır.
        /// </summary>
        private Task<(string OnerilenAd, IReadOnlyList<string> Adlar)> AdOnerisiAlAsync()
        {
            var oturum = _oturum!;
            return Task.Run(() => (oturum.Hesaplar.YeniAdOner(), oturum.Hesaplar.AdlariListele()));
        }

        /// <summary>
        /// Simülasyonun adını ve ne kadar parayla başlanacağını sorar. Ad kutusunda öneri hazır yazar; tutar
        /// önerilmez, kullanıcı kendisi yazar (20.000, 500.000...). Vazgeçerse null döner.
        /// </summary>
        private (string Ad, decimal Tutar)? YeniSimulasyonBilgisiSor(bool ilkAcilis, string onerilenAd, IReadOnlyList<string> adlar)
        {
            string aciklama = ilkAcilis
                ? "Hoş geldiniz! Simülasyonunuza bir ad verin ve ne kadarlık bir yatırımla başlamak istediğinizi TRY olarak girin (gerçek para değildir)."
                : "Yeni simülasyonun adı ve kaç TRY ile başlayacağı. Şu anki simülasyon silinmez, kayıtlı kalır.";

            using var diyalog = new YeniSimulasyonDiyalogu(
                ilkAcilis ? "Simülasyonu başlat" : "Yeni simülasyon", aciklama, onerilenAd, adlar);

            return diyalog.ShowDialog(this) == DialogResult.OK ? (diyalog.Ad, diyalog.Tutar) : null;
        }

        /// <summary>
        /// Verilen ad ve başlangıç tutarıyla yeni bir simülasyon açar (Business: HesapServisi.Olustur + ParaYatir + Ac).
        /// Ad kuralları Olustur'da yeniden denetlenir; kural bozuksa IslemReddedildiException fırlar.
        /// </summary>
        private Task<Hesap> YeniHesapAcAsync(string ad, decimal baslangic)
        {
            var oturum = _oturum!;
            return Task.Run(() =>
            {
                var h = oturum.Hesaplar.Olustur(ad);   // varsayılan para birimi TRY
                oturum.Hesaplar.ParaYatir(h.Id, baslangic);
                return oturum.Hesaplar.Ac(h.Id);   // en son kullanılan: uygulama yeniden açılınca bu gelir
            });
        }

        /// <summary>
        /// Asistanın portföy soruları için aktif simülasyonun özeti. Yalnızca ekranda açık olan hesabın Id'si verilir;
        /// diğer simülasyonlar hiçbir zaman okunmaz. Veritabanı bağlamı tek iş kabul ettiği için kilit alınır ve
        /// iş arka planda yapılır (arayüz donmaz). Henüz simülasyon açılmadıysa null: asistan sayı vermez.
        /// </summary>
        private async Task<string?> PortfoyOzetiAlAsync(CancellationToken iptal)
        {
            var oturum = _oturum;
            int hesapId = _hesapId;
            if (oturum is null || hesapId == 0)
                return null;

            await _kilit.WaitAsync(iptal);
            try
            {
                return await Task.Run(() => _ozetUreticisi.UretAsync(oturum, hesapId), iptal);
            }
            finally
            {
                _kilit.Release();
            }
        }

        /// <summary>
        /// Asistanın risk sorusu ("Portföyümde risk nerede yoğunlaşıyor?") için portföy özeti + risk dağılımı. İkisi tek bir
        /// anlık hesaptan gelir; grafik kartı ve asistanın metni aynı rakamları gösterir. Kilit ve arka plan kuralı
        /// PortfoyOzetiAlAsync ile aynı. Simülasyon açılmadıysa null: grafik çizilmez, asistan sayı vermez.
        /// </summary>
        private async Task<PortfoyRiskDegerlendirmesi?> RiskAlAsync(CancellationToken iptal)
        {
            var oturum = _oturum;
            int hesapId = _hesapId;
            if (oturum is null || hesapId == 0)
                return null;

            await _kilit.WaitAsync(iptal);
            try
            {
                return await Task.Run(() => _ozetUreticisi.RiskIleUretAsync(oturum, hesapId), iptal);
            }
            finally
            {
                _kilit.Release();
            }
        }

        /// <summary>
        /// Asistanın tavsiye/değerlendirme soruları için bir varlığın özeti (yalnızca aktif simülasyonun verisiyle).
        /// Önce şirket verisi alınır: yalnızca ağa çıkar, veritabanına dokunmaz, bu yüzden kilit beklemez ve fiyat akışını
        /// durdurmaz. Sonra kilit alınıp özet arka planda üretilir (arayüz donmaz). Simülasyon açık değilse null.
        /// </summary>
        private async Task<VarlikDegerlendirmesi?> VarlikOzetiAlAsync(VarlikOzetiIstegi istek, CancellationToken iptal)
        {
            var oturum = _oturum;
            int hesapId = _hesapId;
            if (oturum is null || hesapId == 0)
                return null;

            var sirket = await _varlikOzetiUreticisi.SirketVerisiGetirAsync(istek.Sembol, iptal);

            await _kilit.WaitAsync(iptal);
            try
            {
                return await Task.Run(() => _varlikOzetiUreticisi.UretAsync(oturum, hesapId, istek, sirket), iptal);
            }
            finally
            {
                _kilit.Release();
            }
        }

        /// <summary>
        /// Asistanın sembolsüz tavsiye ve piyasa hareketi soruları için tüm kataloğun piyasa görünümü. Önce ABD hisselerinin
        /// analist verisi alınır (yalnızca ağ; kilit beklemez), sonra kilit alınıp özet arka planda üretilir.
        /// Simülasyon açık değilse de piyasa kısmı üretilir; kullanıcı durumu "aktif simülasyon yok" yazılır.
        /// Veritabanı henüz hazır değilse null: asistan sayı vermez.
        /// </summary>
        private async Task<string?> PiyasaGorunumuAlAsync(CancellationToken iptal)
        {
            var oturum = _oturum;
            int hesapId = _hesapId;
            if (oturum is null)
                return null;

            var analistler = await _piyasaGorunumuUreticisi.AnalistleriGetirAsync(iptal);

            await _kilit.WaitAsync(iptal);
            try
            {
                return await Task.Run(() => _piyasaGorunumuUreticisi.UretAsync(oturum, hesapId == 0 ? null : hesapId, analistler), iptal);
            }
            finally
            {
                _kilit.Release();
            }
        }

        /// <summary>
        /// Asistanın doğal dille emir taslağı için aktif simülasyonun ortamı (hesap, varlıklar, tahmin). Ortam BİLEREK
        /// yalnızca tahmin verir; emir kaydedemez. Veritabanı bağlamı tek iş kabul ettiği için hem okuma hem tahmin
        /// kilitle ve arka planda yapılır. Simülasyon açık değilse null: asistan "önce simülasyon aç" der.
        /// </summary>
        private async Task<EmirOrtami?> EmirOrtamiAlAsync(CancellationToken iptal)
        {
            var oturum = _oturum;
            int hesapId = _hesapId;
            if (oturum is null || hesapId == 0)
                return null;

            await _kilit.WaitAsync(iptal);
            try
            {
                var ortam = await Task.Run(() => EmirOrtami.Olustur(oturum.Hesaplar, oturum.Varliklar, oturum.Emirler, hesapId), iptal);
                return ortam with { TahminEt = emir => KilitliTahminAsync(oturum, emir) };
            }
            finally
            {
                _kilit.Release();
            }
        }

        /// <summary>
        /// Asistanın iptal kartı için aktif simülasyonun emirleri (yalnızca okuma). Simülasyon açık değilse null.
        /// </summary>
        private async Task<IptalOrtami?> IptalOrtamiAlAsync(CancellationToken iptal)
        {
            var oturum = _oturum;
            int hesapId = _hesapId;
            if (oturum is null || hesapId == 0)
                return null;

            await _kilit.WaitAsync(iptal);
            try
            {
                return await Task.Run(() => IptalOrtami.Olustur(oturum.Emirler, hesapId), iptal);
            }
            finally
            {
                _kilit.Release();
            }
        }

        /// <summary>
        /// İptal kartında "İptal et"e basıldı. Kurallar Business'ta (EmirIptalTaslagi.Uygula): kart başka simülasyonda
        /// hazırlandıysa hiçbir emir değişmez; yalnızca bekleyen emirler iptal edilir (kayıt silinmez, neden
        /// "Kullanıcı iptali"). Sonuç karta ve durum çubuğuna yazılır, grid'ler tazelenir.
        /// </summary>
        private async Task KarttanIptalEtAsync(EmirIptalKarti kart)
        {
            var oturum = _oturum;
            if (oturum is null)
            {
                kart.Sonuclandi("Simülasyon açık değil; hiçbir emir iptal edilmedi.", basarili: false);
                return;
            }

            await _kilit.WaitAsync();
            try
            {
                int hesapId = _hesapId;
                var sonuclar = await Task.Run(() => kart.Taslak.Uygula(oturum.Emirler, hesapId));
                string metin = EmirIptalTaslagi.SonucMetni(sonuclar);
                bool hepsi = sonuclar.All(s => s.IptalEdildi);
                kart.Sonuclandi(metin, hepsi);
                await TumunuYenileAsync();   // veritabanı bağlamı tek iş kabul eder: tazeleme de kilit içinde
                if (hepsi) BasariYaz(metin); else HataYaz(metin);
            }
            catch (GecersizEmirException ex)
            {
                kart.Sonuclandi(ex.Message, basarili: false);   // ör. kart başka simülasyonda hazırlandı
                HataYaz(ex.Message);
            }
            catch (Exception ex)
            {
                kart.Sonuclandi(KullaniciMesaji(ex), basarili: false);
                HataYaz(KullaniciMesaji(ex));
            }
            finally
            {
                _kilit.Release();
            }
        }

        private async Task<EmirTahmini> KilitliTahminAsync(LidyaOturumu oturum, Emir emir)
        {
            await _kilit.WaitAsync();
            try
            {
                return await Task.Run(() => oturum.Emirler.TahminEtAsync(emir));
            }
            finally
            {
                _kilit.Release();
            }
        }

        /// <summary>
        /// Asistanın emir taslağı kartında "Onayla"ya basıldı: taslağı sağdaki emir formuna yazar. Emir VERİLMEZ;
        /// kullanıcı formu kontrol edip "Emir ver"e kendisi basar. Sıra önemli: miktar türü ve emir türü değişince
        /// adet/fiyat kutuları temizlendiği için önce onlar, sonra değerler yazılır.
        /// Akış iki adımlı kalır: kart ve durum çubuğu kullanıcıyı "Emir ver"e yönlendirir, düğme birkaç saniye yanıp söner.
        /// Önceki taslak verilmeden yenisi onaylanırsa eski kart "yerine yenisi geldi" der, mesaj yenilenir.
        /// </summary>
        private void TaslagiFormaAktar(EmirTaslagiKarti kart)
        {
            // Taslak başka bir simülasyonda hazırlandıysa (tahmini tutar, bakiye o hesaba göre) forma yazılmaz.
            // Kural Business'ta: EmirTaslagiSonucu.FormaAktarimiDogrula.
            try
            {
                kart.Sonuc.FormaAktarimiDogrula(_hesapId);
            }
            catch (GecersizEmirException ex)
            {
                kart.Aktarilamadi(ex.Message);
                HataYaz(ex.Message);
                return;
            }

            var taslak = kart.Taslak;
            var tr = CultureInfo.GetCultureInfo("tr-TR");
            rgMiktarTuru.EditValue = MiktarAdet;
            lueVarlik.EditValue = taslak.Sembol;
            rgYon.EditValue = taslak.Yon;
            cmbEmirTuru.EditValue = taslak.Tur switch
            {
                EmirTuru.Limit => EmirTuruLimit,
                EmirTuru.Stop => EmirTuruStop,
                _ => EmirTuruPiyasa,
            };
            txtAdet.Text = taslak.Adet.ToString("0.########", tr);   // form virgüllü ondalık bekler, binlik ayırıcı yok
            txtFiyat.Text = taslak.Fiyat is { } f ? f.ToString("0.########", tr) : "";

            if (_formdakiTaslak is { } onceki && !ReferenceEquals(onceki, kart))
                onceki.YenisiOnaylandi();
            _formdakiTaslak = kart;

            // Önizleme bir uyarı gösteriyorsa (ör. "Nakit yetersiz") "Emir ver'e bas" yazılmaz: iki mesaj çelişmesin.
            if (_onizlemeUyari)
                DurumuTemizle();
            else
                BilgiYaz(EmirTaslagiKarti.FormDolduMetni);
            btnEmirVer.Focus();
            DikkatCek();
        }

        // ================= "Emir ver" düğmesine dikkat çekme =================

        /// <summary>Yanıp sönme adımı: 8 adım × 400 ms ≈ 3 sn; çift adımlarda vurgu rengi, tek adımlarda normal renk.</summary>
        private const int DikkatAdimSayisi = 8;
        private int _dikkatAdimi;

        /// <summary>"Emir ver" düğmesi birkaç saniye vurgu rengiyle yanıp söner, sonra normale döner.</summary>
        private void DikkatCek()
        {
            _dikkatAdimi = 0;
            DikkatAdimi();
            tmrDikkat.Start();
        }

        private void DikkatAdimi()
        {
            if (_dikkatAdimi >= DikkatAdimSayisi)
            {
                DikkatiBitir();
                return;
            }
            btnEmirVer.Appearance.BackColor = _dikkatAdimi % 2 == 0 ? Tema.Uyari : DevExpress.LookAndFeel.DXSkinColors.FillColors.Primary;
            btnEmirVer.Appearance.ForeColor = _dikkatAdimi % 2 == 0 ? Color.Black : Color.Empty;
            btnEmirVer.Appearance.Options.UseForeColor = _dikkatAdimi % 2 == 0;
            _dikkatAdimi++;
        }

        /// <summary>Yanıp sönmeyi durdurur, düğmeyi Designer'daki görünümüne döndürür.</summary>
        private void DikkatiBitir()
        {
            tmrDikkat.Stop();
            btnEmirVer.Appearance.BackColor = DevExpress.LookAndFeel.DXSkinColors.FillColors.Primary;
            btnEmirVer.Appearance.ForeColor = Color.Empty;
            btnEmirVer.Appearance.Options.UseForeColor = false;
        }

        /// <summary>Ekranı verilen hesaba bağlar (başlık, para birimi, emir formu).</summary>
        private void HesabiGoster(Hesap hesap)
        {
            _hesapId = hesap.Id;
            _hesapParaBirimi = hesap.ParaBirimi;
            ParaBirimiBasliklariniYaz(hesap.ParaBirimi);
            MiktarAlaniniAyarla();
            Text = $"Lidya — Portföy ve Emir Simülatörü  [{hesap.Ad}, {hesap.ParaBirimi}]";
        }

        /// <summary>
        /// Önceki simülasyonun yalnızca ekranda tutulan durumu (yön okları, portföy değeri grafiği) yenisine taşınmasın.
        /// Varlık fiyatları ve fiyat grafiği varlığa ait olduğu için korunur.
        /// </summary>
        private void HesapEkranDurumunuSifirla()
        {
            _grafik.PortfoyuTemizle();
            _formdakiTaslak = null;   // eski simülasyonun taslak kartı asistan sıfırlanınca kaldırılır
            _oncekiPortfoyDegeri = null;
            _oncekiKarZarar = null;
            _portfoyYonu = 0;
            _karZararYonu = 0;
        }

        /// <summary>
        /// "Yeni simülasyon": kullanıcıdan ad ve başlangıç tutarını alır, yeni bir hesap açıp ekranı ona geçirir.
        /// Eski simülasyonun hesabı, emirleri ve işlemleri veritabanında olduğu gibi kalır.
        /// </summary>
        private async Task YeniSimulasyonAsync()
        {
            if (_oturum is null)
                return;

            // Önerilen ad kilit altında alınır; pencere açıkken kilit tutulmaz (fiyat akışı sürebilsin).
            (string OnerilenAd, IReadOnlyList<string> Adlar) oneri;
            await _kilit.WaitAsync();
            try
            {
                oneri = await AdOnerisiAlAsync();
            }
            catch (Exception ex)
            {
                HataYaz(KullaniciMesaji(ex));
                return;
            }
            finally
            {
                _kilit.Release();
            }

            if (YeniSimulasyonBilgisiSor(ilkAcilis: false, oneri.OnerilenAd, oneri.Adlar) is not { } bilgi)
                return;
            decimal baslangic = bilgi.Tutar;

            KontrolleriEtkinlestir(false);
            await _kilit.WaitAsync();
            try
            {
                var hesap = await YeniHesapAcAsync(bilgi.Ad, baslangic);
                HesapEkranDurumunuSifirla();
                HesabiGoster(hesap);
                _asistanPaneli.SimulasyonDegisti(hesap.Ad);
                await SeciciyiTazeleAsync();
                await TumunuYenileAsync();
                BasariYaz($"{hesap.Ad} {SatirDonusturucu.Para(baslangic, hesap.ParaBirimi)} ile başladı.");
            }
            catch (Exception ex)
            {
                HataYaz(KullaniciMesaji(ex));
            }
            finally
            {
                _kilit.Release();
                KontrolleriEtkinlestir(true);
            }
        }

        // ================= Simülasyonlar arası geçiş ve yönetim =================

        /// <summary>Seçici listesi kod tarafından doldurulurken EditValueChanged geçiş başlatmasın.</summary>
        private bool _seciciDolduruluyor;

        /// <summary>
        /// Kayıtlı simülasyona geçer: Business'ta "en son kullanılan" olarak işaretlenir, ekran (portföy, emirler,
        /// yatırımlar, grafik, özet kartları) yeni hesaba göre tazelenir. Fiyat akışı açıksa durmaz: geçiş sırasında
        /// veritabanı kilidi tutulduğu için akış turu o an atlanır, sonraki tur yeni hesapla çalışır.
        /// </summary>
        private async Task SimulasyonaGecAsync(int hesapId)
        {
            if (_oturum is null)
                return;

            KontrolleriEtkinlestir(false);
            await _kilit.WaitAsync();
            try
            {
                await SimulasyonuAcAsync(hesapId);
                BasariYaz($"\"{lueSimulasyon.Text}\" simülasyonuna geçildi.");
            }
            catch (Exception ex)
            {
                HataYaz(KullaniciMesaji(ex));
                await SeciciyiTazeleAsync();   // seçici açık olan simülasyonu göstermeye devam etsin
            }
            finally
            {
                _kilit.Release();
                KontrolleriEtkinlestir(true);
            }
        }

        /// <summary>Geçişin kendisi. Çağıran taraf _kilit'i tutuyor olmalıdır.</summary>
        private async Task SimulasyonuAcAsync(int hesapId)
        {
            var oturum = _oturum!;
            var hesap = await Task.Run(() => oturum.Hesaplar.Ac(hesapId));
            HesapEkranDurumunuSifirla();
            HesabiGoster(hesap);
            _asistanPaneli.SimulasyonDegisti(hesap.Ad);   // geçiş ve açık simülasyonun silinmesi buradan geçer
            await SeciciyiTazeleAsync();
            await TumunuYenileAsync();
        }

        /// <summary>Üstteki seçiciyi kayıtlı simülasyonlarla doldurur ve açık olanı seçili gösterir. Kilit çağıranda.</summary>
        private async Task SeciciyiTazeleAsync()
        {
            var oturum = _oturum!;
            var secenekler = await Task.Run(() =>
                oturum.Hesaplar.Listele().Select(h => new SimulasyonSecenegi(h.Id, h.Ad)).ToList());

            _seciciDolduruluyor = true;
            try
            {
                lueSimulasyon.Properties.DataSource = secenekler;
                lueSimulasyon.Properties.DropDownRows = Math.Clamp(secenekler.Count, 1, 12);
                lueSimulasyon.EditValue = _hesapId;
            }
            finally
            {
                _seciciDolduruluyor = false;
            }
        }

        /// <summary>
        /// "Simülasyonlar" penceresi. Yeniden adlandırma ve silme pencere açıkken yapılır (ISimulasyonIslemleri);
        /// "Aç" veya "Yeni simülasyon" ile kapanırsa o iş burada yapılır.
        /// </summary>
        private async Task SimulasyonlariGosterAsync()
        {
            if (_oturum is null)
                return;

            using var diyalog = new SimulasyonlarDiyalogu(this);
            if (diyalog.ShowDialog(this) != DialogResult.OK)
                return;

            if (diyalog.YeniSimulasyonIstendi)
                await YeniSimulasyonAsync();
            else if (diyalog.AcilacakHesapId is { } id && id != _hesapId)
                await SimulasyonaGecAsync(id);
        }

        /// <summary>
        /// "PDF raporu al": kullanıcı kayıt yerini seçer, rapor verisi Business katmanında hazırlanır
        /// (PortfoyRaporuHazirlayici), PortfoyRaporuPdf yalnızca çizer ve dosyaya yazar.
        /// </summary>
        private async Task PdfRaporuAlAsync()
        {
            if (_oturum is null)
                return;

            string dosyaYolu;
            using (var diyalog = new SaveFileDialog
                   {
                       Title = "Portföy raporunu kaydet",
                       Filter = "PDF dosyası (*.pdf)|*.pdf",
                       DefaultExt = "pdf",
                       AddExtension = true,
                       OverwritePrompt = true,
                       FileName = $"Lidya-Portfoy-Raporu-{DateTime.Now:yyyy-MM-dd-HHmm}.pdf",
                       InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                   })
            {
                if (diyalog.ShowDialog(this) != DialogResult.OK)
                    return;
                dosyaYolu = diyalog.FileName;
            }

            KontrolleriEtkinlestir(false);
            await _kilit.WaitAsync();
            try
            {
                var oturum = _oturum;
                string kaynak = _kaynakSecenekleri[0].StartsWith("Kaynak — ", StringComparison.Ordinal)
                    ? _kaynakSecenekleri[0]["Kaynak — ".Length..]
                    : _kaynakSecenekleri[0];
                var hazirlayici = new PortfoyRaporuHazirlayici(_hesaplayici);
                await Task.Run(async () =>
                {
                    var rapor = await hazirlayici.HazirlaAsync(oturum.Hesaplar.Getir(_hesapId), kaynak);
                    PortfoyRaporuPdf.Kaydet(rapor, dosyaYolu);
                });
                BasariYaz($"PDF raporu kaydedildi: {Path.GetFileName(dosyaYolu)}");
            }
            catch (IOException ex)
            {
                HataYaz($"PDF kaydedilemedi. Dosya başka bir programda açık olabilir. ({ex.Message})");
            }
            catch (UnauthorizedAccessException)
            {
                HataYaz("PDF kaydedilemedi: seçilen klasöre yazma izni yok. Başka bir klasör seçin.");
            }
            catch (Exception ex)
            {
                HataYaz(KullaniciMesaji(ex));
            }
            finally
            {
                _kilit.Release();
                KontrolleriEtkinlestir(true);
            }
        }

        // ---- ISimulasyonIslemleri: Simülasyonlar penceresinin istekleri (her biri veritabanı kilidini alır) ----

        int ISimulasyonIslemleri.AcikHesapId => _hesapId;

        async Task<IReadOnlyList<SimulasyonOzeti>> ISimulasyonIslemleri.OzetleriGetirAsync()
        {
            var oturum = _oturum!;
            await _kilit.WaitAsync();
            try
            {
                return await Task.Run(() => oturum.Hesaplar.OzetleriListeleAsync(_hesaplayici));
            }
            finally
            {
                _kilit.Release();
            }
        }

        async Task ISimulasyonIslemleri.AdDegistirAsync(int hesapId, string yeniAd)
        {
            var oturum = _oturum!;
            await _kilit.WaitAsync();
            try
            {
                await Task.Run(() => oturum.Hesaplar.AdDegistir(hesapId, yeniAd));
                if (hesapId == _hesapId)
                    HesabiGoster(await Task.Run(() => oturum.Hesaplar.Getir(hesapId)));   // pencere başlığı
                await SeciciyiTazeleAsync();
            }
            finally
            {
                _kilit.Release();
            }
        }

        async Task<string?> ISimulasyonIslemleri.SilmeEngeliAsync(int hesapId)
        {
            var oturum = _oturum!;
            await _kilit.WaitAsync();
            try
            {
                return await Task.Run(() => oturum.Hesaplar.SilmeEngeli(hesapId));
            }
            finally
            {
                _kilit.Release();
            }
        }

        async Task ISimulasyonIslemleri.SilAsync(int hesapId)
        {
            var oturum = _oturum!;
            await _kilit.WaitAsync();
            try
            {
                await Task.Run(() => oturum.Hesaplar.Sil(hesapId));

                // Açık olan simülasyon silindiyse ana ekran kalanlardan en son kullanılana geçer.
                if (hesapId == _hesapId)
                {
                    var siradaki = await Task.Run(() => oturum.Hesaplar.SonKullanilaniGetir())
                        ?? throw new KayitBulunamadiException("Hesap", hesapId);   // olmaz: son simülasyon silinemez
                    await SimulasyonuAcAsync(siradaki.Id);
                }
                else
                {
                    await SeciciyiTazeleAsync();
                }
            }
            finally
            {
                _kilit.Release();
            }
        }

        // ================= Para yatırma / çekme =================

        /// <summary>
        /// Tutar diyaloğunu açar, geçerli tutarı Business katmanına iletir (HesapServisi.ParaYatir/ParaCek →
        /// Hesap.ParaYatir/ParaCek, veritabanına yazılır) ve ekranı tazeler. Biçim hataları diyalogda,
        /// iş kuralı hataları (örn. bakiye yetersiz) hata etiketinde gösterilir.
        /// </summary>
        private async Task ParaIslemiAsync(bool yatir)
        {
            if (_oturum is null)
                return;

            string islem = yatir ? "Para yatır" : "Para çek";
            decimal tutar;
            using (var diyalog = new TutarDiyalogu(
                       islem,
                       yatir
                           ? $"Hesabınıza yatırılacak tutarı {_hesapParaBirimi} olarak girin."
                           : $"Hesabınızdan çekilecek tutarı {_hesapParaBirimi} olarak girin. Mevcut nakit: {lblNakit.Text}",
                       yatir ? "Yatırılacak tutar" : "Çekilecek tutar",
                       onayMetni: yatir ? "Yatır" : "Çek"))
            {
                if (diyalog.ShowDialog(this) != DialogResult.OK)
                    return;
                tutar = diyalog.Tutar;
            }

            KontrolleriEtkinlestir(false);
            await _kilit.WaitAsync();
            try
            {
                var oturum = _oturum;
                await Task.Run(() =>
                {
                    if (yatir)
                        oturum.Hesaplar.ParaYatir(_hesapId, tutar);
                    else
                        oturum.Hesaplar.ParaCek(_hesapId, tutar);
                });

                await TumunuYenileAsync();
                BasariYaz($"{SatirDonusturucu.Para(tutar, _hesapParaBirimi)} {(yatir ? "yatırıldı" : "çekildi")}.");
            }
            catch (YetersizBakiyeException b)
            {
                // Genel mesaj "emir" der; para çekmede daha doğru bir cümle kuralım.
                HataYaz($"Bakiye yetersiz. Hesapta {SatirDonusturucu.Para(b.MevcutBakiye, b.ParaBirimi)} var, " +
                        $"çekilmek istenen {SatirDonusturucu.Para(b.GerekenTutar, b.ParaBirimi)}.");
            }
            catch (Exception ex)
            {
                HataYaz(KullaniciMesaji(ex));
            }
            finally
            {
                _kilit.Release();
                KontrolleriEtkinlestir(true);
            }
        }

        // ================= Canlı fiyat akışı =================

        private void AkisiAcKapat()
        {
            tmrAkis.Enabled = !tmrAkis.Enabled;
            btnAkis.Text = tmrAkis.Enabled ? "Fiyat akışını durdur" : "Fiyat akışını başlat";
        }

        /// <summary>
        /// Her 3 saniyede bir: piyasayı bir tur (OynaklikAyarlari.TurDakikasi kadar piyasa zamanı) ilerletir, bekleyen emirleri yeni fiyatlarla işler, ekranı tazeler.
        /// Önceki tur (veya bir emir işlemi) henüz bitmediyse bu tur atlanır; turlar üst üste binmez.
        /// </summary>
        private async Task AkisTuruAsync()
        {
            if (_oturum is null || !_kilit.Wait(0))
                return;

            try
            {
                var oturum = _oturum;
                var sonuclar = await Task.Run(async () =>
                {
                    foreach (var (sembol, fiyat) in _sonFiyatlar)
                        _oncekiFiyatlar[sembol] = fiyat;

                    _piyasa.AdimIlerle();
                    return await oturum.Emirler.BekleyenleriIsleAsync();
                });

                if (IsDisposed)
                    return;   // tur sürerken pencere kapandıysa

                SonuclariBildir(sonuclar, verilenEmir: null);
                await TumunuYenileAsync();
            }
            catch (Exception ex)
            {
                // Bir turdaki hata akışı ve uygulamayı durdurmasın; mesaj gösterilir, sonraki turda tekrar denenir.
                if (!IsDisposed)
                    HataYaz(KullaniciMesaji(ex));
            }
            finally
            {
                _kilit.Release();
            }
        }

        // ================= Emir verme =================

        /// <summary>
        /// Girdileri doğrular, emri kaydeder ve bekleyen emirleri hemen bir kez işler
        /// (piyasa emri akış kapalıyken de anında gerçekleşsin diye). Hatalar hata etiketinde gösterilir.
        /// </summary>
        private async Task EmirVerAsync()
        {
            if (_oturum is null)
                return;

            // 1) Biçim doğrulaması (arayüz seviyesi): alanlar dolu mu, sayı mı?
            //    İş kuralları (adet > 0, hissede tam adet, bakiye yeterli mi...) Domain/Business'ta kontrol edilir.
            DikkatiBitir();
            if (!GirdileriOku(out var girdi, out string? hata))
            {
                HataYaz(hata!);
                return;
            }

            KontrolleriEtkinlestir(false);
            await _kilit.WaitAsync();
            try
            {
                var oturum = _oturum;
                var (emir, sonuclar) = await Task.Run(async () =>
                {
                    var hesap = oturum.Hesaplar.Getir(_hesapId);
                    var varlik = oturum.Varliklar.SembolIleGetir(girdi.Sembol);

                    // Emir türüne göre doğru alt sınıf (çok biçimlilik); doğrulama emrin constructor'ında.
                    Emir yeni = girdi.Tur switch
                    {
                        EmirTuruLimit => new LimitEmri(hesap, varlik, girdi.Yon, girdi.Adet, girdi.Fiyat!.Value),
                        EmirTuruStop => new StopEmri(hesap, varlik, girdi.Yon, girdi.Adet, girdi.Fiyat!.Value),
                        _ => new PiyasaEmri(hesap, varlik, girdi.Yon, girdi.Adet),
                    };
                    await oturum.Emirler.EmirVerAsync(yeni);   // ön kontrol (tutar ≥ 1 kuruş) kayıttan ÖNCE

                    return (yeni, await oturum.Emirler.BekleyenleriIsleAsync());
                });

                SonuclariBildir(sonuclar, verilenEmir: emir);
                _onizlemeGizli = true;   // sonuç mesajı tek başına görünsün; kullanıcı formu değiştirince önizleme döner

                // Form asistanın taslağıyla doldurulmuştu: kart da "emir verildi" der. Bir sonraki emir artık taslaksız.
                _formdakiTaslak?.EmirVerildi(emir.Id);
                _formdakiTaslak = null;

                await TumunuYenileAsync();
            }
            catch (Exception ex)
            {
                HataYaz(KullaniciMesaji(ex));
            }
            finally
            {
                _kilit.Release();
                KontrolleriEtkinlestir(true);
            }
        }

        private sealed record EmirGirdisi(string Sembol, EmirYonu Yon, string Tur, decimal Adet, decimal? Fiyat);

        // ================= Emir iptali =================

        /// <summary>
        /// Emirler grid'inde bir satıra sağ tıklanınca "Emri iptal et" seçeneğini ekler. Yalnızca "Bekliyor"
        /// durumundaki emirde etkindir; gerçekleşmiş/iptal edilmiş emirde soluk görünür.
        /// </summary>
        private void EmirMenusunuGoster(object? sender, PopupMenuShowingEventArgs e)
        {
            if (e.MenuType != GridMenuType.Row || e.Menu is null || gvEmirler.GetRow(e.HitInfo.RowHandle) is not EmirSatiri satir)
                return;

            gvEmirler.FocusedRowHandle = e.HitInfo.RowHandle;   // sağ tıklanan satır seçili görünsün
            var oge = new DevExpress.Utils.Menu.DXMenuItem("Emri iptal et", async (_, _) => await EmirIptalEtAsync(satir))
            {
                Enabled = satir.BekliyorMu && _oturum is not null && btnEmirVer.Enabled,
            };
            e.Menu.Items.Add(oge);
        }

        /// <summary>
        /// Onay sorar, bekleyen emri Business katmanında iptal eder (EmirServisi.IptalEt → durum "İptal edildi",
        /// neden "Kullanıcı iptali") ve grid'i, özetleri tazeler. Emir bu arada gerçekleştiyse anlaşılır mesaj verir.
        /// </summary>
        private async Task EmirIptalEtAsync(EmirSatiri satir)
        {
            if (_oturum is null || !btnEmirVer.Enabled)
                return;
            if (!satir.BekliyorMu)
            {
                HataYaz($"#{satir.No} emri {satir.Durum.ToLower(Tr)}; yalnızca bekleyen emirler iptal edilebilir.");
                return;
            }

            string emirMetni = $"#{satir.No} {satir.Sembol} {satir.Yon} {satir.Adet} adet ({satir.Tur}" +
                               (satir.EmirFiyati.Length > 0 ? $" @ {satir.EmirFiyati}" : "") + ")";
            var cevap = XtraMessageBox.Show(this, $"{emirMetni} emri iptal edilsin mi?",
                "Emri iptal et", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (cevap != DialogResult.Yes)
                return;

            KontrolleriEtkinlestir(false);
            await _kilit.WaitAsync();
            try
            {
                var oturum = _oturum;
                await Task.Run(() => oturum.Emirler.IptalEt(satir.No));   // yalnızca Bekliyor durumunda çalışır
                await TumunuYenileAsync();
                BasariYaz($"{emirMetni} iptal edildi.");
            }
            catch (GecersizEmirException)
            {
                // Onay beklerken fiyat akışı emri gerçekleştirmiş olabilir.
                await TumunuYenileAsync();
                HataYaz($"#{satir.No} emri artık beklemede değil (bu arada gerçekleşmiş olabilir); iptal edilemedi.");
            }
            catch (Exception ex)
            {
                HataYaz(KullaniciMesaji(ex));
            }
            finally
            {
                _kilit.Release();
                KontrolleriEtkinlestir(true);
            }
        }

        /// <summary>Formdaki alanları okur. Eksik veya sayı olmayan girdide false ve anlaşılır bir mesaj döner.</summary>
        private bool GirdileriOku(out EmirGirdisi girdi, out string? hata)
        {
            girdi = null!;
            hata = null;

            if (lueVarlik.EditValue is not string sembol || sembol.Length == 0)
            {
                hata = "Lütfen bir varlık seçin.";
                lueVarlik.Focus();
                return false;
            }

            var yon = rgYon.EditValue is EmirYonu y ? y : EmirYonu.Al;
            string tur = SeciliEmirTuru;

            decimal? fiyat = null;
            if (tur != EmirTuruPiyasa)
            {
                if (!GirdiOkuyucu.SayiOku(txtFiyat.Text, $"{tur} fiyatı", out decimal f, out hata))
                {
                    txtFiyat.Focus();
                    return false;
                }
                fiyat = f;
            }

            decimal adet;
            if (TutarIleMi)
            {
                // Tutar girildi: önizlemedeki hesapla aynı şekilde adede çevrilir (hisse tam adet, döviz kesirli).
                if (!TutardanAdetHesapla(out adet, out hata))
                {
                    txtAdet.Focus();
                    return false;
                }
            }
            else if (!GirdiOkuyucu.SayiOku(txtAdet.Text, "Adet", out adet, out hata))
            {
                txtAdet.Focus();
                return false;
            }

            girdi = new EmirGirdisi(sembol, yon, tur, adet, fiyat);
            return true;
        }

        // ================= Tutarla alım ve önizleme =================

        private bool TutarIleMi => rgMiktarTuru.EditValue as string == MiktarTutar;

        /// <summary>Adet/Tutar seçimine göre miktar alanının etiketini ve ipucunu değiştirir.</summary>
        private void MiktarAlaniniAyarla()
        {
            lblMiktar.Text = TutarIleMi ? $"Tutar ({_hesapParaBirimi})" : "Adet";
            txtAdet.Properties.NullValuePrompt = TutarIleMi ? "örn. 10.000" : "örn. 10";
            txtAdet.Text = "";
        }

        /// <summary>
        /// Önizlemede kullanılacak birim fiyat, HESAP para biriminde. Limit/stop emrinde geçerli bir fiyat yazıldıysa
        /// o fiyat (emir o fiyattan gerçekleşmeye çalışır), yoksa güncel fiyat. Çeviri Business'taki kur servisiyle.
        /// </summary>
        private bool BirimFiyatiBul(out VarlikSatiri varlik, out decimal birimFiyat, out string? hata)
        {
            birimFiyat = 0;
            hata = null;
            varlik = (lueVarlik.GetSelectedDataRow() as VarlikSatiri)!;
            if (varlik is null)
            {
                hata = "Lütfen bir varlık seçin.";
                return false;
            }

            decimal fiyat = varlik.GuncelFiyatSayi;
            if (SeciliEmirTuru != EmirTuruPiyasa
                && GirdiOkuyucu.SayiOku(txtFiyat.Text, "Fiyat", out var girilen, out _) && girilen > 0)
                fiyat = girilen;

            if (fiyat <= 0)
            {
                hata = $"{varlik.Sembol} için güncel fiyat yok; biraz sonra tekrar deneyin.";
                return false;
            }

            try
            {
                birimFiyat = _kurServisi.Cevir(fiyat, varlik.ParaBirimiDeger, _hesapParaBirimi);
                return true;
            }
            catch (LidyaException ex)
            {
                hata = $"Kur çevrilemedi: {ex.Message}";
                return false;
            }
        }

        /// <summary>Tutar kutusundaki değeri, komisyon dahil o tutarla alınabilecek adede çevirir.</summary>
        private bool TutardanAdetHesapla(out decimal adet, out string? hata)
        {
            adet = 0;
            string metin = GirdiOkuyucu.BinlikAyraclariniTemizle(txtAdet.Text);
            if (!GirdiOkuyucu.PozitifTutarOku(metin, "Tutar", out decimal tutar, out hata))
                return false;
            if (!BirimFiyatiBul(out var varlik, out decimal birimFiyat, out hata))
                return false;

            adet = EmirOnizleyici.TutardanAdet(tutar, birimFiyat, KomisyonOrani, varlik.TurDeger);
            if (adet <= 0)
            {
                hata = $"{SatirDonusturucu.Para(tutar, _hesapParaBirimi)} ile 1 {(varlik.TurDeger == VarlikTuru.Hisse ? "adet" : "birim")} " +
                       $"{varlik.Sembol} bile alınamıyor (1 adet ≈ {SatirDonusturucu.Para(birimFiyat, _hesapParaBirimi)}).";
                return false;
            }
            return true;
        }

        /// <summary>
        /// Emir vermeden önce: kaç adet işlem göreceği, tahmini tutar (komisyon dahil) ve işlem sonrası kalan nakit.
        /// Sadece bilgi amaçlıdır; asıl hesap emir gerçekleşirken Business katmanında yapılır.
        /// </summary>
        private void OnizlemeyiGuncelle()
        {
            if (_onizlemeGizli)
            {
                // Emir az önce verildi: aynı formun önizlemesi ("Nakit yetersiz…") sonuç mesajıyla çelişmesin.
                OnizlemeYaz("", uyari: false);
                return;
            }

            var secili = lueVarlik.GetSelectedDataRow() as VarlikSatiri;
            bool satis = rgYon.EditValue is EmirYonu.Sat;
            if (secili is null || string.IsNullOrWhiteSpace(txtAdet.Text))
            {
                // Satış seçiliyse adet yazılmadan da satılabilir adet görünsün.
                string bos = satis && secili is not null
                    ? SatilabilirMetni(Satilabilir(secili.Sembol), secili.TurDeger)
                    : TutarIleMi ? "Tutarı girin; kaç adet alınacağı burada görünecek." : "";
                OnizlemeYaz(bos, uyari: satis && secili is not null && Satilabilir(secili.Sembol).Adet <= 0);
                return;
            }

            decimal adet;
            string? hata;
            if (TutarIleMi)
            {
                if (!TutardanAdetHesapla(out adet, out hata))
                {
                    OnizlemeYaz(hata!, uyari: true);
                    return;
                }
            }
            else if (!GirdiOkuyucu.SayiOku(txtAdet.Text, "Adet", out adet, out hata) || adet <= 0)
            {
                OnizlemeYaz(hata ?? "Adet sıfırdan büyük olmalı.", uyari: true);
                return;
            }

            // Çok büyük adette "adet × fiyat" decimal sınırını aşabilir; hesaplamadan önce durdur.
            if (adet > Emir.EnBuyukAdet)
            {
                OnizlemeYaz($"Adet çok büyük; tek emirde en fazla {Emir.EnBuyukAdet.ToString("N0", Tr)} girilebilir.", uyari: true);
                return;
            }

            if (!BirimFiyatiBul(out var varlik, out decimal birimFiyat, out hata))
            {
                OnizlemeYaz(hata!, uyari: true);
                return;
            }

            var yon = rgYon.EditValue is EmirYonu y ? y : EmirYonu.Al;
            var o = EmirOnizleyici.Hesapla(yon, adet, birimFiyat, KomisyonOrani, _sonNakit);
            string adetMetni = SatirDonusturucu.Adet(o.Adet, varlik.TurDeger);
            string P(decimal t) => SatirDonusturucu.Para(t, _hesapParaBirimi);

            string ilkSatir = yon == EmirYonu.Al
                ? $"{adetMetni} adet {varlik.Sembol} alınacak ≈ {P(o.Tutar)}"
                : $"{adetMetni} adet {varlik.Sembol} satılacak ≈ {P(o.Tutar)}";
            string ikinciSatir = yon == EmirYonu.Al
                ? $"Tahmini maliyet: {P(o.NetTutar)}\n(komisyon {P(o.Komisyon)} dahil)"
                : $"Tahmini gelir: {P(o.NetTutar)}\n(komisyon {P(o.Komisyon)} düşülmüş)";
            string ucuncuSatir = o.NakitYetersiz
                ? $"Nakit yetersiz! {P(-o.KalanNakit)} eksik."
                : $"İşlem sonrası nakit: {P(o.KalanNakit)}";

            if (yon == EmirYonu.Sat)
            {
                // Satış: satılabilir adet (pozisyon − bekleyen satışlar). Yetmiyorsa Business'ın reddedeceği mesaj önceden görünür.
                var s = Satilabilir(varlik.Sembol);
                if (!s.Yeterli(adet))
                {
                    string red = SatilabilirAdetAsildiException.Mesaj(s.Sembol, s.PozisyonAdedi, s.BekleyenSatisAdedi, s.Adet);
                    OnizlemeYaz(s.PozisyonAdedi <= 0 ? red : $"{red}\n{SatilabilirMetni(s, varlik.TurDeger)}", uyari: true);
                    return;
                }
                OnizlemeYaz($"{ilkSatir}\n{ikinciSatir}\n{ucuncuSatir}\n{SatilabilirMetni(s, varlik.TurDeger)}", uyari: false);
                return;
            }

            OnizlemeYaz($"{ilkSatir}\n{ikinciSatir}\n{ucuncuSatir}", uyari: o.NakitYetersiz);
        }

        /// <summary>Seçili hesapta varlığın satılabilir adedi; hiç pozisyon ve bekleyen satış yoksa sıfır.</summary>
        private SatilabilirAdet Satilabilir(string sembol) =>
            _satilabilir.TryGetValue(sembol, out var s) ? s : new SatilabilirAdet(sembol, 0m, 0m);

        /// <summary>"Satılabilir: 4 adet (pozisyon 10, bekleyen satış 6)" ya da "THYAO pozisyonunuz yok."</summary>
        private static string SatilabilirMetni(SatilabilirAdet s, VarlikTuru tur) =>
            s.PozisyonAdedi <= 0
                ? $"{s.Sembol} pozisyonunuz yok; satış emri verilemez."
                : $"Satılabilir: {SatirDonusturucu.Adet(s.Adet, tur)} adet (pozisyon {SatirDonusturucu.Adet(s.PozisyonAdedi, tur)}, " +
                  $"bekleyen satış {SatirDonusturucu.Adet(s.BekleyenSatisAdedi, tur)})";

        private void OnizlemeYaz(string metin, bool uyari)
        {
            _onizlemeUyari = uyari && !string.IsNullOrWhiteSpace(metin);
            lblOnizleme.Text = metin;
            lblOnizleme.Appearance.ForeColor = uyari ? ZararRengi : Color.Empty;   // Empty = skin'in metin rengi
        }

        // ================= Sağ paneldeki mesajlar: aynı anda tek güncel mesaj =================
        //   - Durum mesajı (lblHata) tek satırdır: yeni bir işlem eskisinin yerine yazar.
        //   - Kullanıcı formu değiştirince eski durum mesajı silinir ("Emir verildi" yeni forma ait değildir).
        //   - Emir verilince önizleme, form değişene kadar gizlenir: sonuç mesajıyla çelişen bir uyarı görünmez.

        private string _sonFormDurumu = "";
        private bool _onizlemeGizli;
        private bool _onizlemeUyari;

        /// <summary>Formun o anki değerleri; değişip değişmediğini anlamak için (fiyat tazelemesi formu değiştirmez).</summary>
        private string FormDurumu() =>
            $"{lueVarlik.EditValue}|{rgYon.EditValue}|{cmbEmirTuru.EditValue}|{rgMiktarTuru.EditValue}|{txtAdet.Text}|{txtFiyat.Text}";

        /// <summary>Formdaki bir alan değişti: değer gerçekten farklıysa eski mesaj silinir, önizleme yeniden görünür.</summary>
        private void FormDegisti()
        {
            string durum = FormDurumu();
            if (durum != _sonFormDurumu)
            {
                _sonFormDurumu = durum;
                _onizlemeGizli = false;
                DurumuTemizle();
            }
            OnizlemeyiGuncelle();
        }

        private void DurumuTemizle() => lblHata.Text = "";

        /// <summary>
        /// Motorun işleme sonuçlarını hata/bilgi etiketine yazar. Motor, bakiye veya pozisyon yetmeyen emri
        /// exception fırlatmak yerine İPTAL eder ve nedenini sonuçta döner; kullanıcı bunu burada görür.
        /// </summary>
        private void SonuclariBildir(IReadOnlyList<IsleyisSonucu> sonuclar, Emir? verilenEmir)
        {
            // Az önce verilen emrin sonucu öncelikli; yoksa bu turda bir şey olan son emir.
            var sonuc = sonuclar.FirstOrDefault(s => ReferenceEquals(s.Emir, verilenEmir))
                        ?? sonuclar.LastOrDefault(s => s.Durum is IsleyisDurumu.Gerceklesti or IsleyisDurumu.IptalEdildi);

            if (sonuc is null)
            {
                if (verilenEmir is not null)
                    BilgiYaz($"Emir verildi (No {verilenEmir.Id}).");
                return;
            }

            var emir = sonuc.Emir;
            string ozet = $"{emir.Varlik.Sembol} {(emir.Yon == EmirYonu.Al ? "alış" : "satış")} ({SatirDonusturucu.TurAdi(emir)}, No {emir.Id})";
            if (ReferenceEquals(emir, verilenEmir))
                ozet = $"Emir verildi: {ozet}";

            switch (sonuc.Durum)
            {
                case IsleyisDurumu.Gerceklesti when sonuc.Islem is { } islem:
                    BasariYaz($"{ozet} gerçekleşti: {SatirDonusturucu.Adet(islem.Adet, emir.Varlik.Tur)} adet @ " +
                              $"{SatirDonusturucu.Fiyat(islem.Fiyat, emir.Varlik)}.");
                    break;
                case IsleyisDurumu.IptalEdildi:
                    HataYaz($"{ozet} reddedildi ve iptal edildi. {sonuc.HataMesaji}");
                    break;
                case IsleyisDurumu.Islenemedi:
                    HataYaz($"{ozet} şu an işlenemedi, sonraki turda tekrar denenecek. {sonuc.HataMesaji}");
                    break;
                case IsleyisDurumu.Bekliyor:
                    BilgiYaz($"{ozet}. Koşul sağlanınca gerçekleşecek; fiyat akışını başlatmayı unutmayın.");
                    break;
            }
        }

        /// <summary>Exception'ı kullanıcıya gösterilecek Türkçe, anlaşılır bir mesaja çevirir.</summary>
        private static string KullaniciMesaji(Exception ex) => ex switch
        {
            YetersizBakiyeException b =>
                $"Bakiye yetersiz. Hesapta {SatirDonusturucu.Para(b.MevcutBakiye, b.ParaBirimi)} var, " +
                $"bu emir için {SatirDonusturucu.Para(b.GerekenTutar, b.ParaBirimi)} gerekiyor.",
            SatilabilirAdetAsildiException s => s.Message,   // "THYAO pozisyonunuz yok, satış emri verilemez." vb.
            YetersizPozisyonException p =>
                $"Elinizde yeterli {p.Sembol} yok. Eldeki adet: {p.MevcutAdet.ToString("0.####", Tr)}, " +
                $"satılmak istenen: {p.IstenenAdet.ToString("0.####", Tr)}.",
            GecersizEmirException g => $"Geçersiz emir: {g.Message}",
            LidyaException d => d.Message,   // diğer kendi hatalarımız zaten Türkçe ve açıklayıcı
            _ => $"Beklenmeyen bir hata oluştu: {ex.Message}",
        };

        // ================= Ekranı tazeleme =================

        /// <summary>
        /// Veriyi arka planda hazırlar, sonra UI thread'inde özet etiketlerini, üç grid'i ve kaynak bilgisini doldurur.
        /// Çağıran taraf _kilit'i tutuyor olmalıdır.
        /// </summary>
        private async Task TumunuYenileAsync()
        {
            if (_oturum is null)
                return;

            var oturum = _oturum;
            var veri = await Task.Run(() => EkranVerisiHazirlaAsync(oturum));

            // Buradan sonrası UI thread'inde.
            if (IsDisposed)
                return;

            DegisenFiyatlariIsaretle(veri.Varliklar);
            Bagla(gridPortfoy, gvPortfoy, veri.Pozisyonlar);
            Bagla(gridEmirler, gvEmirler, veri.Emirler);
            Bagla(gridYatirimlar, gvYatirimlar, veri.Islemler);
            IslemOzetiniGoster();
            OzetSeritleriniGoster(veri);
            Bagla(gridVarliklar, gvVarliklar, veri.Varliklar);
            if (!lueVarlik.IsPopupOpen)
                lueVarlik.Properties.DataSource = veri.Varliklar;

            OzetiGoster(veri.Ozet, veri.BekleyenEmirSayisi);
            _portfoySembolleri = veri.Pozisyonlar.Select(p => p.Sembol).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _pozisyonSatirlari = veri.Pozisyonlar.ToDictionary(p => p.Sembol, StringComparer.OrdinalIgnoreCase);
            _islemSatirlari = veri.Islemler;   // grafikteki alış/satış işaretleri için
            _satilabilir = veri.Satilabilir;
            _seviyeler = veri.Seviyeler;
            foreach (var kayit in veri.YeniFiyatKayitlari)
                GrafigeKayitEkle(kayit);
            GrafikVerisiniEkle(veri.Varliklar, veri.Ozet);
            SeciliFiyatiGoster();
            OnizlemeyiGuncelle();
            lblGuncelleme.Text = $"Son güncelleme {DateTime.Now:HH:mm:ss}";
            _kaynakSecenekleri = KaynakSecenekleri(veri.KaynakMetni);
            KaynakMetniniSigdir();
            lblKaynak.ToolTip = veri.KaynakAyrintisi;
        }

        /// <summary>Arka planda çalışır: Business katmanından veriyi alıp satırlara çevirir. Kontrollere DOKUNMAZ.</summary>
        private async Task<EkranVerisi> EkranVerisiHazirlaAsync(LidyaOturumu oturum)
        {
            var hesap = oturum.Hesaplar.Getir(_hesapId);
            var ozet = await _hesaplayici.HesaplaAsync(hesap);

            // Portföy
            var pozisyonVarliklari = hesap.Pozisyonlar.ToDictionary(p => p.Varlik.Sembol, p => p.Varlik);
            var pozisyonSatirlari = ozet.Pozisyonlar
                .Select(d => SatirDonusturucu.PozisyonaCevir(d, pozisyonVarliklari[d.Sembol], ozet.ParaBirimi))
                .ToList();

            // Emirler (gerçekleşenlerin fiyatı ve tutarı işlem kaydından)
            var islemListesi = oturum.Islemler.HesabinIslemleri(_hesapId);   // en yeni önce
            var islemler = islemListesi.ToDictionary(i => i.EmirId);
            var emirler = oturum.Emirler.HesabinEmirleri(_hesapId);
            var emirSatirlari = emirler
                .Select(e => SatirDonusturucu.EmreCevir(e, islemler.GetValueOrDefault(e.Id), hesap.ParaBirimi))
                .ToList();

            // Yatırımlarım: gerçekleşmiş tüm alış ve satışlar
            var islemSatirlari = islemListesi
                .Select(i => SatirDonusturucu.IslemeCevir(i, hesap.ParaBirimi))
                .ToList();

            // Varlıklar ve güncel fiyatları
            var varliklar = oturum.Varliklar.Listele();
            var varlikSatirlari = new List<VarlikSatiri>();
            var alinanFiyatlar = new List<(Varlik, decimal, string)>();
            foreach (var varlik in varliklar)
            {
                decimal? fiyat = await FiyatAlAsync(varlik);
                if (fiyat is { } f)
                {
                    _sonFiyatlar[varlik.Sembol] = f;
                    // Kayıtta fiyatın geldiği kaynak da tutulur (örn. "TCMB + simüle gün içi hareket").
                    alinanFiyatlar.Add((varlik, f,
                        _fiyatlar.KullanilanKaynaklar.GetValueOrDefault(varlik.Sembol) ?? FiyatKaynaklari.Canli));
                }

                varlikSatirlari.Add(SatirDonusturucu.VarligaCevir(
                    varlik, fiyat,
                    _oncekiFiyatlar.TryGetValue(varlik.Sembol, out var onceki) ? onceki : null,
                    _fiyatlar.KullanilanKaynaklar.GetValueOrDefault(varlik.Sembol)));
            }

            var (kaynakMetni, kaynakAyrintisi) = KaynakBilgisi(varliklar);

            // Fiyat geçmişi: Business her varlık için en fazla dakikada bir kayıt yazar (her tick'te değil).
            IReadOnlyList<FiyatKaydi> yeniKayitlar = [];
            try
            {
                yeniKayitlar = oturum.FiyatGecmisi.KaydetGerekirse(alinanFiyatlar, DateTime.UtcNow);
            }
            catch (LidyaException)
            {
                // Geçmiş yazılamadıysa ekran yine tazelenir; bir sonraki turda tekrar denenir.
            }

            // Fiyat grafiğindeki yatay seviyeler: açık pozisyonların ortalama maliyeti.
            var seviyeler = new List<GrafikSeviyesi>();
            foreach (var d in ozet.Pozisyonlar)
            {
                // Maliyet hesap para biriminde tutulur, grafik ise varlığın biriminde: güncel kurla çevrilir
                // (USD hissede "bugünkü kurla başa baş fiyatı" anlamına gelir).
                try
                {
                    decimal maliyet = _kurServisi.Cevir(d.OrtalamaMaliyet, ozet.ParaBirimi, d.FiyatParaBirimi);
                    seviyeler.Add(SatirDonusturucu.MaliyetSeviyesi(pozisyonVarliklari[d.Sembol], maliyet));
                }
                catch (LidyaException)
                {
                    // Kur yoksa çizgi çizilmez; grafiğin geri kalanı etkilenmez.
                }
            }

            // Bekleyen limit/stop emirleri (fiyatları zaten varlığın biriminde). Gerçekleşen veya iptal olan emir
            // "Bekliyor" olmaktan çıktığı için bir sonraki tazelemede listeden, dolayısıyla grafikten düşer.
            seviyeler.AddRange(emirler
                .Where(e => e.Durum == EmirDurumu.Bekliyor)
                .Select(SatirDonusturucu.EmirSeviyesi)
                .OfType<GrafikSeviyesi>());

            return new EkranVerisi(ozet, pozisyonSatirlari, emirSatirlari, islemSatirlari, varlikSatirlari, seviyeler, yeniKayitlar,
                emirler.Count(e => e.Durum == EmirDurumu.Bekliyor), kaynakMetni, kaynakAyrintisi,
                SatisKontrolu.HepsiniHesapla(hesap, emirler));   // emir formunun satış önizlemesi için
        }

        /// <summary>Tek bir varlığın fiyatı; alınamazsa null (grid'de "alınamadı" yazar, uygulama durmaz).</summary>
        private async Task<decimal?> FiyatAlAsync(Varlik varlik)
        {
            try
            {
                return await _fiyatlar.GuncelFiyatAlAsync(varlik);
            }
            catch (LidyaException)
            {
                return null;
            }
        }

        /// <summary>Alt çubuk metni: her piyasanın fiyatı hangi kaynaktan geliyor, döviz kuru hangi güne ait.</summary>
        private (string Metin, string Ayrinti) KaynakBilgisi(IReadOnlyList<Varlik> varliklar)
        {
            // Aynı kaynağı kullanan piyasalar tek grupta: "ABD: Finnhub + ... | BIST: Simülasyon | Döviz: TCMB + ..."
            var parcalar = varliklar
                .GroupBy(v => v.Piyasa)
                .Select(g => (Piyasa: SatirDonusturucu.PiyasaAdi(g.Key),
                              Kaynak: _fiyatlar.KullanilanKaynaklar.GetValueOrDefault(g.First().Sembol) ?? "—"))
                .GroupBy(p => p.Kaynak)
                .Select(g => $"{string.Join(", ", g.Select(p => p.Piyasa))}: {g.Key}");

            string kurTarihi = _gunlukKur.SonKurlar is { } kurlar
                ? $" ({kurlar.Kaynak} kuru {kurlar.KurTarihi:dd.MM.yyyy})"
                : "";

            string metin = "Kaynak — " + string.Join(" | ", parcalar) + kurTarihi;
            string ayrinti = metin + Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine, _fiyatlar.Gunluk.Concat(_kurServisi.Gunluk).TakeLast(15));
            return (metin, ayrinti);
        }

        /// <summary>
        /// Alt çubuktaki kaynak metninin uzundan kısaya biçimleri; çubuk dar olunca sığan ilki gösterilir (tamamı ipucunda).
        ///   tam:  "Kaynak — ABD: Finnhub + simüle gün içi hareket | BIST: Simülasyon | Döviz: TCMB + … (TCMB kuru 07.12.2026)"
        ///   orta: "ABD: Finnhub · BIST: Simülasyon · Döviz: TCMB"   ("+ simüle gün içi hareket" ekleri ve kur tarihi düşer)
        ///   kısa: "Finnhub · Simülasyon · TCMB"
        /// </summary>
        private static string[] KaynakSecenekleri(string tam)
        {
            string govde = tam.StartsWith("Kaynak — ", StringComparison.Ordinal) ? tam["Kaynak — ".Length..] : tam;
            int parantez = govde.LastIndexOf(" (", StringComparison.Ordinal);
            if (parantez > 0)
                govde = govde[..parantez];   // kur tarihi

            var gruplar = govde.Split(" | ")
                .Select(g => g.Split(": ", 2))
                .Select(p => (Piyasa: p[0], Kaynak: p.Length > 1 ? p[1].Split(" + ")[0] : ""))
                .ToList();
            string orta = string.Join(" · ", gruplar.Select(g => $"{g.Piyasa}: {g.Kaynak}"));
            string kisa = string.Join(" · ", gruplar.Select(g => g.Kaynak).Distinct());
            return [tam, orta, kisa];
        }

        private string[] _kaynakSecenekleri = ["Fiyat kaynağı: —"];

        /// <summary>Kaynak etiketine, mevcut genişliğe sığan en uzun biçimi yazar; hiçbiri sığmazsa en kısa "…" ile kısalır.</summary>
        private void KaynakMetniniSigdir()
        {
            int genislik = lblKaynak.ClientSize.Width;
            var yazi = lblKaynak.Appearance.Font;
            lblKaynak.Text = _kaynakSecenekleri.FirstOrDefault(s => TextRenderer.MeasureText(s, yazi).Width <= genislik)
                             ?? _kaynakSecenekleri[^1];
        }

        /// <summary>
        /// Listeyi grid'e bağlar; odaktaki satır ve kaydırma konumu korunur, böylece her 3 saniyede
        /// bir yenilenen grid kullanıcının baktığı yerden kaymaz. Generic: üç satır türü için de aynı metod.
        /// </summary>
        private static void Bagla<T>(GridControl grid, GridView gorunum, List<T> satirlar)
        {
            int odak = gorunum.FocusedRowHandle;
            int ustSatir = gorunum.TopRowIndex;

            grid.DataSource = satirlar;

            if (odak >= 0 && odak < satirlar.Count)
                gorunum.FocusedRowHandle = odak;
            gorunum.TopRowIndex = ustSatir;
        }

        // ================= Yatırımlarım sekmesi =================

        /// <summary>
        /// Alt özet şeridini grid'de GÖRÜNEN satırlardan doldurur: filtre yoksa tüm işlemler,
        /// filtre varsa (örn. sadece THYAO satışları) yalnızca süzülenler.
        /// </summary>
        private void IslemOzetiniGoster()
        {
            var gorunenler = Enumerable.Range(0, gvYatirimlar.DataRowCount)
                .Select(i => gvYatirimlar.GetRow(gvYatirimlar.GetVisibleRowHandle(i)))
                .OfType<IslemSatiri>();
            var ozet = IslemOzeti.Topla(gorunenler);

            lblToplamAlis.Text = SatirDonusturucu.Para(ozet.ToplamAlis, _hesapParaBirimi);
            lblToplamSatis.Text = SatirDonusturucu.Para(ozet.ToplamSatis, _hesapParaBirimi);
            lblToplamKomisyon.Text = SatirDonusturucu.Para(ozet.ToplamKomisyon, _hesapParaBirimi);
            lblIslemSayisi.Text = gvYatirimlar.ActiveFilterEnabled && !string.IsNullOrEmpty(gvYatirimlar.ActiveFilterString)
                ? $"{ozet.IslemSayisi} (filtreli)"
                : ozet.IslemSayisi.ToString();
        }

        /// <summary>
        /// Portföy, Emirler ve Varlıklar sekmelerinin alt özet şeritleri (yalnızca altta yer kalınca görünürler).
        /// Değerler ekrandaki satırlardan toplanır; Varlıklar'daki değişim önceki günün kapanışına göredir.
        /// </summary>
        private void OzetSeritleriniGoster(EkranVerisi veri)
        {
            string P(decimal t) => SatirDonusturucu.Para(t, _hesapParaBirimi);

            // Portföy: toplam pozisyon değeri, toplam kâr/zarar, pozisyon sayısı.
            decimal karZarar = veri.Pozisyonlar.Sum(p => p.KarZararSayi);
            ozetPortfoy[0].Text = P(veri.Pozisyonlar.Sum(p => p.GuncelDegerSayi));
            ozetPortfoy[1].Text = SatirDonusturucu.IsaretliPara(karZarar, _hesapParaBirimi);
            ozetPortfoy[1].Appearance.ForeColor = IsaretRengi(karZarar) ?? Color.Empty;
            ozetPortfoy[2].Text = veri.Pozisyonlar.Count.ToString();

            // Emirler: duruma göre sayılar.
            int Say(EmirDurumu d) => veri.Emirler.Count(e => e.Durum == SatirDonusturucu.DurumAdi(d));
            ozetEmirler[0].Text = Say(EmirDurumu.Bekliyor).ToString();
            ozetEmirler[1].Text = Say(EmirDurumu.Gerceklesti).ToString();
            ozetEmirler[2].Text = Say(EmirDurumu.IptalEdildi).ToString();

            // Varlıklar: bugün (önceki kapanışa göre) yükselen/düşen ve en çok artan/azalan.
            var degisimler = new List<(string Sembol, decimal Yuzde)>();
            foreach (var v in veri.Varliklar.Where(v => v.GuncelFiyatSayi > 0))
            {
                if (_grafik.OncekiKapanis(v.Sembol, DateTime.Now) is { } onceki && onceki > 0)
                    degisimler.Add((v.Sembol, Math.Round((v.GuncelFiyatSayi - onceki) / onceki * 100m, 2)));
            }
            if (degisimler.Count == 0)
            {
                foreach (var etiket in ozetVarliklar)
                    etiket.Text = "—";
                return;
            }
            ozetVarliklar[0].Text = $"▲ {degisimler.Count(d => d.Yuzde > 0)}  /  ▼ {degisimler.Count(d => d.Yuzde < 0)}";
            var enCok = degisimler.MaxBy(d => d.Yuzde);
            var enAz = degisimler.MinBy(d => d.Yuzde);
            ozetVarliklar[1].Text = $"{enCok.Sembol}  {SatirDonusturucu.Yuzde(enCok.Yuzde)}";
            ozetVarliklar[1].Appearance.ForeColor = IsaretRengi(enCok.Yuzde) ?? Color.Empty;
            ozetVarliklar[2].Text = $"{enAz.Sembol}  {SatirDonusturucu.Yuzde(enAz.Yuzde)}";
            ozetVarliklar[2].Appearance.ForeColor = IsaretRengi(enAz.Yuzde) ?? Color.Empty;
        }

        /// <summary>Yön kolonu: Alış yeşil, Satış kırmızı.</summary>
        private void YonRenklendir(RowCellStyleEventArgs e)
        {
            if (e.Column.FieldName == "Yon" && gvYatirimlar.GetRow(e.RowHandle) is IslemSatiri satir)
            {
                e.Appearance.ForeColor = satir.YonDeger == EmirYonu.Al ? KarRengi : ZararRengi;
                e.Appearance.Font = KalinSatirYazisi;
            }
        }

        // ================= Grafik sekmesi =================

        /// <summary>
        /// Her ekran tazelemesinde çağrılır: tüm varlıkların fiyatını ve portföy toplam değerini bellekteki
        /// grafik geçmişine ekler (son 100 nokta), Grafik sekmesi açıksa grafikleri yeniden çizer.
        /// </summary>
        private void GrafikVerisiniEkle(List<VarlikSatiri> varliklar, PortfoyOzeti ozet)
        {
            var simdi = DateTime.Now;
            foreach (var satir in varliklar.Where(v => v.GuncelFiyatSayi > 0))
                _grafik.FiyatEkle(satir.Sembol, simdi, satir.GuncelFiyatSayi, satir.Kaynak);
            _grafik.PortfoyEkle(simdi, ozet.ToplamDeger);

            _tumVarliklar = varliklar;
            GrafikVarlikListesiniGuncelle();
        }

        /// <summary>
        /// Grafik sekmesindeki varlık listesini doldurur: "Sadece portföyümdekiler" işaretliyse yalnızca açık
        /// pozisyonu olan varlıklar. Seçili varlık listede kalmadıysa ilk varlık seçilir.
        /// </summary>
        private void GrafikVarlikListesiniGuncelle()
        {
            var liste = chkSadecePortfoy.Checked
                ? _tumVarliklar.Where(v => _portfoySembolleri.Contains(v.Sembol)).ToList()
                : _tumVarliklar;

            if (!lueGrafikVarlik.IsPopupOpen)
                lueGrafikVarlik.Properties.DataSource = liste;

            var secili = lueGrafikVarlik.EditValue as string;
            if (secili is null || !liste.Any(v => v.Sembol == secili))
                lueGrafikVarlik.EditValue = liste.FirstOrDefault()?.Sembol;   // varsayılan: listedeki ilk varlık

            GrafikleriCiz();
        }

        /// <summary>Çift tıklanan satırın varlığını Grafik sekmesinde açar (başlık veya filtre satırı değilse).</summary>
        private void SatirdanGrafigeGit(GridView gorunum)
        {
            var tik = gorunum.CalcHitInfo(gorunum.GridControl.PointToClient(MousePosition));
            if (tik.InRow && tik.RowHandle >= 0 && gorunum.GetRow(tik.RowHandle) is IRozetliSatir satir)
                GrafigeGit(satir.Sembol);
        }

        /// <summary>Grafik sekmesine geçer ve verilen varlığı seçer.</summary>
        private void GrafigeGit(string sembol)
        {
            // Satılıp kapanmış bir pozisyonun işlemine tıklandıysa varlık filtrede yoktur: filtreyi kaldır.
            if (chkSadecePortfoy.Checked && !_portfoySembolleri.Contains(sembol))
                chkSadecePortfoy.Checked = false;   // CheckedChanged listeyi yeniler

            lueGrafikVarlik.EditValue = sembol;
            tabAna.SelectedTabPage = tabGrafik;     // SelectedPageChanged grafikleri çizer
        }

        /// <summary>Grafik sekmesi görünüyorsa seçili varlığın fiyat grafiğini ve portföy grafiğini çizer.</summary>
        private void GrafikleriCiz()
        {
            if (tabAna.SelectedTabPage != tabGrafik)
                return;   // görünmeyen grafiği boşuna çizmeyelim; sekmeye geçilince çizilir

            string aralik = rgGrafikAraligi.EditValue as string ?? GrafikAraligi24Saat;
            var seciliVarlik = lueGrafikVarlik.GetSelectedDataRow() as VarlikSatiri;

            // "Alımdan beri": seçili varlıkta alış yoksa seçenek pasif; seçiliyse 30 güne düşer.
            DateTime? ilkAlim = seciliVarlik is null ? null : IlkAlimZamani(seciliVarlik.Sembol);
            rgGrafikAraligi.Properties.Items[2].Enabled = ilkAlim is not null;
            if (aralik == GrafikAraligiAlimdanBeri && ilkAlim is null)
            {
                rgGrafikAraligi.EditValue = GrafikAraligi30Gun;   // SelectedIndexChanged grafiği yeniden çizer
                return;
            }

            if (seciliVarlik is { } varlik)
            {
                var seviyeler = _seviyeler.Where(s => s.Sembol == varlik.Sembol).ToList();
                IReadOnlyList<GrafikNoktasi> noktalar;
                DateTime aralikBasi;
                string baslik = $"{varlik.Sembol} — {varlik.Ad}";
                bool gunlukEksen;
                switch (aralik)
                {
                    case GrafikAraligi30Gun:
                        noktalar = _grafik.GunlukFiyatlar(varlik.Sembol);
                        aralikBasi = noktalar.Count > 0 ? noktalar[0].Zaman : DateTime.Now;
                        baslik += " (son 30 iş günü)";
                        gunlukEksen = true;
                        break;
                    case GrafikAraligiAlimdanBeri:
                        aralikBasi = ilkAlim!.Value;
                        noktalar = _grafik.AraliktakiFiyatlar(varlik.Sembol, aralikBasi);
                        baslik += $" · Alımdan beri ({aralikBasi:dd.MM.yyyy}'dan itibaren)";
                        gunlukEksen = DateTime.Now - aralikBasi > TimeSpan.FromDays(2);   // birkaç saatse saat:dakika
                        break;
                    default:
                        noktalar = _grafik.Fiyatlar(varlik.Sembol);
                        aralikBasi = DateTime.Now.AddHours(-24);
                        gunlukEksen = false;
                        break;
                }

                var isaretler = GorunenIslemler(varlik.Sembol, noktalar, aralikBasi);
                // Seviyeler ve işlem işaretleri de Y aralığına katılır ki ekranın dışında kalmasınlar.
                // Nokta işaretleri yalnızca saf günlük veride (30 gün): sık dakikalık veride kalabalık olurdu.
                SeriyiDoldur(chartFiyat, noktalar, baslik,
                    $"Fiyat ({varlik.ParaBirimi})", varlik.TurDeger == VarlikTuru.Doviz ? "N4" : "N2",
                    seviyeler.Select(s => s.Fiyat).Concat(isaretler.Select(i => i.FiyatSayi)),
                    gunluk: gunlukEksen, noktaIsaretli: aralik == GrafikAraligi30Gun);
                IslemIsaretleriniCiz(isaretler);
                SeviyeleriCiz(chartFiyat, seviyeler, varlik.GuncelFiyatSayi);
                SonFiyatiYaz(noktalar, varlik);
                KaynakYaz(noktalar);
            }
            else
            {
                SeriyiDoldur(chartFiyat, Array.Empty<GrafikNoktasi>(),
                    chkSadecePortfoy.Checked ? "Portföyünüzde açık pozisyon yok" : "Varlık seçin", "Fiyat", "N2");
                SeviyeleriCiz(chartFiyat, Array.Empty<GrafikSeviyesi>(), 0);
                IslemIsaretleriniCiz([]);
                ttlSonFiyat.Text = "";
                ttlKaynak.Text = "";
            }

            // Portföy değeri: eksen en az ±%0,5 aralık gösterir; değişim binde birden azsa grafikte kısa not çıkar.
            SeriyiDoldur(chartPortfoy, _grafik.Portfoy(), "Portföy toplam değeri",
                $"Değer ({_hesapParaBirimi})", "N2", enAzAralikOrani: 0.01, notBasligi: ttlPortfoyNotu);
        }

        /// <summary>Sağ üstteki son fiyat: son iki noktaya göre ▲ yeşil, ▼ kırmızı, değişmediyse nötr.</summary>
        private void SonFiyatiYaz(IReadOnlyList<GrafikNoktasi> noktalar, VarlikSatiri varlik)
        {
            if (noktalar.Count == 0)
            {
                ttlSonFiyat.Text = "";
                return;
            }

            decimal son = noktalar[^1].Deger;
            int yon = noktalar.Count > 1 ? Math.Sign(son - noktalar[^2].Deger) : 0;
            string fiyat = $"{son.ToString(varlik.TurDeger == VarlikTuru.Doviz ? "N4" : "N2", Tr)} {varlik.ParaBirimi}";

            ttlSonFiyat.Text = (yon > 0 ? "▲ " : yon < 0 ? "▼ " : "") + fiyat;
            ttlSonFiyat.TextColor = yon > 0 ? Tema.Kar : yon < 0 ? Tema.Zarar : Tema.Metin;
        }

        /// <summary>Varlıktaki ilk alışın zamanı (yerel saat); hiç alış yoksa null ("Alımdan beri" seçeneği pasif olur).</summary>
        private DateTime? IlkAlimZamani(string sembol)
        {
            var alislar = _islemSatirlari.Where(i => i.Sembol == sembol && i.YonDeger == EmirYonu.Al).ToList();
            return alislar.Count == 0 ? null : alislar.Min(i => i.Zaman).ToLocalTime();
        }

        /// <summary>
        /// Seçili varlığın, grafiğin zaman aralığına düşen gerçekleşmiş işlemleri. Aralık: seçili görünümün başı
        /// (24 saat önce / 30 günlük verinin ilk günü), veri daha eskiden başlıyorsa ilk nokta. Aralık dışındaki işlem
        /// çizilmez; yoksa eksen o işleme kadar uzar ve fiyat çizgisi sıkışırdı.
        /// </summary>
        private List<IslemSatiri> GorunenIslemler(string sembol, IReadOnlyList<GrafikNoktasi> noktalar, DateTime aralikBasi)
        {
            if (noktalar.Count == 0)
                return [];
            var bas = noktalar[0].Zaman < aralikBasi ? noktalar[0].Zaman : aralikBasi;
            return _islemSatirlari
                .Where(i => i.Sembol == sembol && i.Zaman.ToLocalTime() >= bas)
                .ToList();
        }

        /// <summary>
        /// İşlemleri fiyat grafiğine işaret olarak koyar: alış yeşil ▲, satış kırmızı ▼ (işlem zamanı ve fiyatı).
        /// Üzerine gelince ipucu: "01.12.2026 17:48 — Alış, 15 adet @ 50,8380 TRY". İşlem yoksa işaret çizilmez.
        /// </summary>
        private void IslemIsaretleriniCiz(IReadOnlyList<IslemSatiri> islemler)
        {
            foreach (var (seri, yon) in new[] { (serAlislar, EmirYonu.Al), (serSatislar, EmirYonu.Sat) })
            {
                seri.Points.BeginUpdate();
                seri.Points.Clear();
                foreach (var islem in islemler.Where(i => i.YonDeger == yon))
                {
                    var zaman = islem.Zaman.ToLocalTime();
                    seri.Points.Add(new SeriesPoint(zaman, (double)islem.FiyatSayi)
                    {
                        ToolTipHint = $"{zaman:dd.MM.yyyy HH:mm} — {islem.Yon}, " +
                                      $"{islem.AdetSayi.ToString("0.####", Tr)} adet @ {islem.Fiyat}",
                    });
                }
                seri.Points.EndUpdate();
            }
        }

        /// <summary>
        /// Grafiğin altındaki kaynak satırı: çizilen noktaların geldiği kaynaklar, ilk görülme sırasıyla.
        /// Simüle geçmiş varsa gerçek veri olmadığı ayrıca belirtilir.
        /// </summary>
        private void KaynakYaz(IReadOnlyList<GrafikNoktasi> noktalar)
        {
            var kaynaklar = noktalar.Select(n => n.Kaynak).OfType<string>().Where(k => k.Length > 0).Distinct().ToList();
            if (kaynaklar.Count == 0)
            {
                ttlKaynak.Text = "";
                return;
            }

            ttlKaynak.Text = "Kaynak: " + string.Join(" · ", kaynaklar)
                + (kaynaklar.Contains(FiyatKaynaklari.SimuleGecmis) ? "  (simüle geçmiş gerçek veri değildir)" : "");
        }

        /// <summary>
        /// Grafiğin tek serisini noktalarla doldurur; eksenleri etiketler (X saat:dakika veya gün.ay, Y fiyat/değer).
        /// Y aralığı veriye (ve varsa <paramref name="ekDegerler"/> seviyelerine) göre ayarlanır, kenarda pay bırakılır.
        /// </summary>
        /// <param name="gunluk">true: 30 günlük görünüm (eksen gün.ay, noktalar işaretli); false: 24 saat (saat:dakika).</param>
        /// <param name="enAzAralikOrani">Y ekseninin değerin en az bu oranı kadar aralık göstermesi (bkz. YAraliginiAyarla).</param>
        /// <param name="notBasligi">Değişim ihmal edilebilir düzeydeyse kısa notun yazılacağı başlık (yoksa not yazılmaz).</param>
        private static void SeriyiDoldur(ChartControl grafik, IReadOnlyList<GrafikNoktasi> noktalar,
            string baslik, string yEkseni, string sayiBicimi, IEnumerable<decimal>? ekDegerler = null, bool gunluk = false,
            bool? noktaIsaretli = null, double enAzAralikOrani = 0, ChartTitle? notBasligi = null)
        {
            var seri = grafik.Series[0];
            if (seri.View is LineSeriesView cizgi)   // günlük kapanışlar nokta nokta görünsün
                cizgi.MarkerVisibility = (noktaIsaretli ?? gunluk) ? DefaultBoolean.True : DefaultBoolean.False;
            seri.Points.BeginUpdate();
            seri.Points.Clear();
            foreach (var nokta in noktalar)
                seri.Points.Add(new SeriesPoint(nokta.Zaman, (double)nokta.Deger));
            seri.Points.EndUpdate();

            grafik.Titles[0].Text = baslik;

            if (grafik.Diagram is XYDiagram diyagram)
            {
                EksenGorunumu(diyagram);   // koyu temaya uyumlu eksen ve ızgara (diyagram sonradan oluştuysa da)
                // X ekseni başlığı yok: saat/gün etiketleri zaten zamanı gösteriyor, başlık yalnızca yer kaplıyordu.
                diyagram.AxisX.Title.Visibility = DefaultBoolean.False;
                diyagram.AxisX.DateTimeScaleOptions.AggregateFunction = AggregateFunction.None;
                // Etiketler sığmazsa döndürülmez (dikey etiketler grafiği daraltır), aradakiler gizlenir.
                diyagram.AxisX.Label.ResolveOverlappingOptions.AllowRotate = false;
                diyagram.AxisX.Label.ResolveOverlappingOptions.AllowStagger = false;
                diyagram.AxisX.Label.ResolveOverlappingOptions.AllowHide = true;
                if (gunluk)
                {
                    diyagram.AxisX.DateTimeScaleOptions.MeasureUnit = DateTimeMeasureUnit.Hour;
                    diyagram.AxisX.DateTimeScaleOptions.GridAlignment = DateTimeGridAlignment.Day;
                    diyagram.AxisX.Label.TextPattern = "{A:dd.MM}";
                }
                else
                {
                    diyagram.AxisX.DateTimeScaleOptions.MeasureUnit = DateTimeMeasureUnit.Second;
                    diyagram.AxisX.DateTimeScaleOptions.GridAlignment = DateTimeGridAlignment.Minute;   // etiketler dakikaya oturur
                    diyagram.AxisX.Label.TextPattern = "{A:HH:mm}";                                      // saniye gösterilmez
                }

                diyagram.AxisY.Title.Text = yEkseni;
                diyagram.AxisY.Title.Visibility = DefaultBoolean.True;
                diyagram.AxisY.WholeRange.AlwaysShowZeroLevel = false;   // küçük hareketler görünsün
                diyagram.AxisY.Label.TextPattern = "{V:" + sayiBicimi + "}";
                double? kucukDegisim = YAraliginiAyarla(diyagram.AxisY, noktalar.Select(n => n.Deger).Concat(ekDegerler ?? []),
                    enAzAralikOrani);
                if (notBasligi is not null)
                {
                    notBasligi.Text = kucukDegisim is { } y
                        ? $"Bu aralıkta değişim ihmal edilebilir düzeyde (%{y.ToString("N2", Tr)}); eksen ±%{(enAzAralikOrani * 50).ToString("N1", Tr)} aralığı gösteriyor."
                        : "";
                    notBasligi.Visibility = kucukDegisim is null ? DefaultBoolean.False : DefaultBoolean.True;
                }
            }
        }

        /// <summary>
        /// Y eksenini verinin en küçük ve en büyük değerine göre ayarlar, üstte ve altta aralığın %15'i kadar pay
        /// bırakır. Tüm değerler aynıysa (tek nokta, hareketsiz fiyat) değerin binde 2'si kadar pay verilir;
        /// böylece çizgi ne kenara yapışır ne de kocaman bir aralıkta düz görünür.
        ///
        /// <paramref name="enAzAralikOrani"/> verilirse eksen değerin en az bu oranı kadar bir aralığı gösterir
        /// (portföy grafiğinde 0,01 → en az ±%0,5). Böylece 48.643 TRY'lik portföyde 5 TRY'lik oynama ekranı
        /// dolduran bir dalga gibi görünmez; küçük değişim küçük görünür.
        /// </summary>
        /// <returns>Değişim çok küçükse (aralık, değerin binde birinden az) değişimin yüzdesi; değilse null.</returns>
        private static double? YAraliginiAyarla(AxisY eksen, IEnumerable<decimal> degerler, double enAzAralikOrani = 0)
        {
            var liste = degerler.ToList();
            if (liste.Count == 0)
            {
                eksen.WholeRange.Auto = true;
                eksen.VisualRange.Auto = true;
                return null;
            }

            double enKucuk = (double)liste.Min();
            double enBuyuk = (double)liste.Max();
            double aralik = enBuyuk - enKucuk;
            double merkez = (enBuyuk + enKucuk) / 2;
            double enAzAralik = Math.Abs(merkez) * enAzAralikOrani;

            double alt, ust;
            if (enAzAralik > 0 && aralik < enAzAralik)
            {
                // Değişim, gösterilecek en küçük aralıktan az: eksen değerin etrafında sabit genişlikte kalır.
                alt = merkez - enAzAralik / 2;
                ust = merkez + enAzAralik / 2;
            }
            else
            {
                double pay = aralik > 0 ? aralik * 0.15 : Math.Max(Math.Abs(enBuyuk) * 0.002, 0.0001);
                alt = enKucuk - pay;
                ust = enBuyuk + pay;
            }
            eksen.WholeRange.SetMinMaxValues(alt, ust);
            eksen.VisualRange.SetMinMaxValues(alt, ust);

            double yuzde = merkez == 0 ? 0 : aralik / Math.Abs(merkez) * 100;
            return enAzAralikOrani > 0 && liste.Count > 1 && yuzde < 0.1 ? yuzde : null;
        }

        /// <summary>
        /// Fiyat grafiğine yatay seviyeleri çizer; önceki çizgiler her seferinde silinir, böylece kapanan pozisyonun
        /// veya gerçekleşen/iptal olan emrin çizgisi kendiliğinden kalkar.
        /// Maliyet çizgisi kesiklidir; güncel fiyat ile maliyet arası hafif yeşil (kârda) veya kırmızı (zararda) bantla
        /// vurgulanır. Bant çok saydamdır ki çizgi ve yazılar okunur kalsın.
        /// </summary>
        private static void SeviyeleriCiz(ChartControl grafik, IReadOnlyList<GrafikSeviyesi> seviyeler, decimal guncelFiyat)
        {
            if (grafik.Diagram is not XYDiagram diyagram)
                return;

            diyagram.AxisY.ConstantLines.Clear();
            diyagram.AxisY.Strips.Clear();

            foreach (var seviye in seviyeler)
            {
                bool maliyetMi = seviye.Tur == SeviyeTuru.Maliyet;
                var renk = maliyetMi ? Tema.Metin : Tema.Uyari;

                var cizgi = new ConstantLine(seviye.Etiket, (double)seviye.Fiyat)
                {
                    Color = renk,
                    ShowInLegend = false,
                };
                cizgi.LineStyle.DashStyle = maliyetMi ? DashStyle.Dash : DashStyle.Solid;
                cizgi.LineStyle.Thickness = maliyetMi ? 2 : 1;
                cizgi.Title.Text = seviye.Etiket;
                cizgi.Title.TextColor = renk;
                cizgi.Title.Alignment = ConstantLineTitleAlignment.Far;   // etiket sağ uçta, çizginin üstünde
                diyagram.AxisY.ConstantLines.Add(cizgi);

                // Kâr/zarar bandı: maliyet ile güncel fiyat arası.
                if (maliyetMi && guncelFiyat > 0 && guncelFiyat != seviye.Fiyat)
                {
                    bool kardaMi = guncelFiyat > seviye.Fiyat;
                    var bant = new Strip("Kâr/zarar bandı",
                        (double)Math.Min(guncelFiyat, seviye.Fiyat),
                        (double)Math.Max(guncelFiyat, seviye.Fiyat))
                    {
                        Color = Color.FromArgb(32, kardaMi ? Tema.Kar : Tema.Zarar),   // hafif: ~%12 opaklık
                        ShowInLegend = false,
                        ShowAxisLabel = false,
                    };
                    bant.FillStyle.FillMode = FillMode.Solid;
                    diyagram.AxisY.Strips.Add(bant);
                }
            }
        }

        private void OzetiGoster(PortfoyOzeti ozet, int bekleyenEmirSayisi)
        {
            // Portföy değeri: rengi nötr kalır (renk yalnızca kâr/zarar kartında); ok son değişimin yönünü gösterir.
            if (_oncekiPortfoyDegeri is { } oncekiDeger && ozet.ToplamDeger != oncekiDeger)
                _portfoyYonu = Math.Sign(ozet.ToplamDeger - oncekiDeger);
            _oncekiPortfoyDegeri = ozet.ToplamDeger;
            lblPortfoyDegeri.Text = SatirDonusturucu.YonOku(_portfoyYonu) + SatirDonusturucu.Para(ozet.ToplamDeger, ozet.ParaBirimi);

            lblNakit.Text = SatirDonusturucu.Para(ozet.Nakit, ozet.ParaBirimi);
            _sonNakit = ozet.Nakit;

            // Kâr/zarar: renk işarete göre (kâr yeşil, zarar kırmızı), ok son değişimin yönüne göre.
            if (_oncekiKarZarar is { } oncekiKz && ozet.ToplamKarZarar != oncekiKz)
                _karZararYonu = Math.Sign(ozet.ToplamKarZarar - oncekiKz);
            _oncekiKarZarar = ozet.ToplamKarZarar;
            lblKarZarar.Text = SatirDonusturucu.YonOku(_karZararYonu) + SatirDonusturucu.IsaretliPara(ozet.ToplamKarZarar, ozet.ParaBirimi);
            lblKarZarar.Appearance.ForeColor = IsaretRengi(ozet.ToplamKarZarar) ?? Color.Empty;

            lblBekleyenEmir.Text = bekleyenEmirSayisi.ToString();
        }

        // ================= Canlı hissiyat: satır vurgusu =================

        /// <summary>
        /// Yeni gelen fiyatları ekrandakilerle karşılaştırır; değişen sembolleri vurgulanmak üzere işaretler.
        /// İlk yüklemede (önceki fiyat yokken) vurgu yapılmaz.
        /// </summary>
        private void DegisenFiyatlariIsaretle(IEnumerable<VarlikSatiri> satirlar)
        {
            foreach (var satir in satirlar)
            {
                if (satir.GuncelFiyatSayi <= 0)
                    continue;
                if (_ekrandakiFiyatlar.TryGetValue(satir.Sembol, out var eski) && eski != satir.GuncelFiyatSayi)
                    _vurgu.Isaretle(satir.Sembol, artis: satir.GuncelFiyatSayi > eski);
                _ekrandakiFiyatlar[satir.Sembol] = satir.GuncelFiyatSayi;
            }

            if (_vurgu.AktifVarMi)
                tmrVurgu.Start();
        }

        /// <summary>Grid satırının arka planını vurgu rengine boyar (vurgu sönmüşse dokunmaz).</summary>
        private void SatiriVurgula(GridView gorunum, RowStyleEventArgs e)
        {
            if (e.RowHandle < 0)
                return;
            var sembol = gorunum.GetRowCellValue(e.RowHandle, "Sembol") as string;
            // Vurgu, skin'in o anki satır zeminine doğru söner (koyu temada beyaza değil laciverte).
            if (_vurgu.Renk(sembol, gorunum.PaintAppearance.Row.BackColor) is { } renk)
            {
                e.Appearance.BackColor = renk;
                e.HighPriority = true;   // seçili satır renginin üstüne de çizilsin
            }
        }

        /// <summary>Vurgu sönerken grid'leri yeniden çizer; sönmüş vurgu kalmayınca zamanlayıcı durur.</summary>
        private void VurguyuCiz()
        {
            // RowStyle, satır görünümü yeniden hesaplanınca çağrılır; sadece yeniden boyamak (InvalidateRows) yetmez.
            gvVarliklar.LayoutChanged();
            gvPortfoy.LayoutChanged();
            if (!_vurgu.AktifVarMi)
                tmrVurgu.Stop();
        }

        /// <summary>
        /// Sağ paneldeki "Seçili varlık" kartını emir formunda seçili varlıkla doldurur: güncel fiyat, önceki günün
        /// kapanışına göre değişim ve varsa pozisyon. Varlık seçili değilse kart "Varlık seçin" der.
        /// </summary>
        private void SeciliFiyatiGoster()
        {
            if (lueVarlik.GetSelectedDataRow() is not VarlikSatiri satir)
            {
                kartSeciliVarlik.Goster(null, null, null);
                return;
            }

            decimal? gunlukDegisim = null;
            if (satir.GuncelFiyatSayi > 0 && _grafik.OncekiKapanis(satir.Sembol, DateTime.Now) is { } onceki && onceki > 0)
                gunlukDegisim = Math.Round((satir.GuncelFiyatSayi - onceki) / onceki * 100m, 2);

            kartSeciliVarlik.Goster(satir, gunlukDegisim, _pozisyonSatirlari.GetValueOrDefault(satir.Sembol));
        }

        // ================= Emir formu yardımcıları =================

        /// <summary>Piyasa emrinde fiyat girilmez: emir o anki fiyattan gerçekleşir.</summary>
        private void FiyatAlaniniAyarla()
        {
            bool piyasaMi = SeciliEmirTuru == EmirTuruPiyasa;
            txtFiyat.Enabled = !piyasaMi;
            if (piyasaMi)
                txtFiyat.EditValue = null;
        }

        private string SeciliEmirTuru => cmbEmirTuru.EditValue as string ?? EmirTuruPiyasa;

        private void KontrolleriEtkinlestir(bool etkin)
        {
            btnEmirVer.Enabled = etkin;
            btnAkis.Enabled = etkin;
            btnParaYatir.Enabled = etkin;
            btnParaCek.Enabled = etkin;
            btnYeniSimulasyon.Enabled = etkin;
            lueSimulasyon.Enabled = etkin;
            btnSimulasyonlar.Enabled = etkin;
            btnPdfRaporu.Enabled = etkin;
        }

        private void HataYaz(string mesaj)
        {
            lblHata.Appearance.ForeColor = ZararRengi;
            lblHata.Text = mesaj;
        }

        private void BilgiYaz(string mesaj)
        {
            lblHata.Appearance.ForeColor = Tema.IkincilMetin;
            lblHata.Text = mesaj;
        }

        private void BasariYaz(string mesaj)
        {
            lblHata.Appearance.ForeColor = KarRengi;
            lblHata.Text = mesaj;
        }

        // ================= Renkler =================

        /// <summary>Pozitif değer yeşil, negatif kırmızı, sıfır varsayılan renk.</summary>
        private static Color? IsaretRengi(decimal deger) =>
            deger > 0 ? KarRengi : deger < 0 ? ZararRengi : null;

        private static void KarZararRenklendir(GridView gorunum, RowCellStyleEventArgs e, string kolon1, string? kolon2, string hamAlan)
        {
            if (e.Column.FieldName != kolon1 && e.Column.FieldName != kolon2)
                return;
            if (gorunum.GetRowCellValue(e.RowHandle, hamAlan) is decimal deger && IsaretRengi(deger) is { } renk)
                e.Appearance.ForeColor = renk;
        }

        /// <summary>Form kapanırken veritabanı bağlantısını ve HTTP istemcisini bırakır (Designer'daki Dispose çağırır).</summary>
        private void KaynaklariBirak()
        {
            _oturum?.Dispose();
            _http.Dispose();
        }
    }
}
