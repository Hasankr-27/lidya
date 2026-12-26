using DevExpress.Utils;
using DevExpress.XtraBars.Docking2010;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.ButtonsPanelControl;
using Lidya.Business.Sirket;
using Lidya.Business.YapayZeka;
using Lidya.Domain.Exceptions;
using Lidya.UI.Sunum;

namespace Lidya.UI;

/// <summary>
/// "Asistan" sekmesi: finans kavramlarını açıklayan yapay zeka sohbeti.
/// İş mantığı içermez; soruyu AsistanServisi'ne iletir, cevabı balon olarak gösterir.
///
///   ┌ Başlık ... ● Finans Asistanı (yedekte: ● Çevrimdışı yedek · 429 kota [Yeniden dene])  [Seçili varlığı değerlendir]  [Sohbeti temizle] ┐
///   │ (asistan balonu, solda)                                                     │
///   │                                              (kullanıcı balonu, sağda)      │
///   │ Veriler getiriliyor... → Asistan yazıyor...                                 │
///   │ [Görünüm kartı: analist, fiyat hedefi, teknik — koddan hesaplanır]           │
///   │ [Risk kartı: pozisyon ağırlıkları halkası + para birimi çubukları — risk sorusunda] │
///   │ (asistanın açıklaması)                                                      │
///   │ (haber başlıkları balonu: kaynak ve tarihleriyle, varsa)                    │
///   ├ Hazır sorular                                                         [▼/▲] ┤  ← GroupControl, açılır kapanır
///   ├ Kavramlar  [Limit emri nedir?] [Stop emri ne işe yarar?] [Komisyon nasıl hesaplanıyor?] ┤
///   ├ Portföyüm  [Portföyümde risk nerede yoğunlaşıyor?] [En çok nerede zarardayım?] ...  ┤
///   ├ Piyasa     [Bugün öne çıkanlar] [Son 30 günde en çok hareket edenler]                ┤
///   ├ Emir ver   [AAPL'yi 340 dolardan 5 adet al] [THYAO 280'in altına düşerse 10 adet sat] [Bekleyen emirlerimi iptal et] ┤
///   │   → asistan "Emir taslağı" kartı gösterir: [Onayla, formu doldur] [Vazgeç]; emri kullanıcı "Emir ver" ile verir
///   │   → iptal isteğinde "Emir iptali" kartı: eşleşen bekleyen emirler + [İptal et] [Vazgeç]; iptali kullanıcı yapar
///   ├ [ mesaj kutusu (Enter gönderir, Shift+Enter yeni satır) ]         [Gönder]   ┤
///   ├ Yapay zeka yatırım tavsiyesi vermez. Eğitim amaçlıdır.                       ┤
///   └ Google Gemini ile çalışır (küçük punto)                                      ┘
///
/// Donmama: cevap "await" ile beklenir; istek arka planda sürerken arayüz çalışmaya devam eder.
/// Sohbet yalnızca bellektedir (AsistanServisi), veritabanına yazılmaz.
/// </summary>
public sealed class AsistanPaneli : XtraUserControl
{
    public static readonly string[] HazirSorular = { "Limit emri nedir?", "Stop emri ne işe yarar?", "Komisyon nasıl hesaplanıyor?" };

    /// <summary>Portföy soruları: bunlarda aktif simülasyonun özeti modele gönderilir (bkz. NiyetSiniflandirici).</summary>
    public static readonly string[] PortfoySorulari =
    {
        "Portföyümde risk nerede yoğunlaşıyor?", "En çok nerede zarardayım?", "Nakit oranım ne?", "Bekleyen emirlerim ne durumda?",
    };

    /// <summary>Piyasa soruları: bunlarda tüm kataloğun piyasa görünümü modele gönderilir (bkz. PiyasaGorunumuUreticisi).</summary>
    public static readonly string[] PiyasaSorulari = { "Bugün öne çıkanlar", "Son 30 günde en çok hareket edenler" };

    /// <summary>
    /// Doğal dille emir örnekleri: asistan cümleyi onaylanacak bir emir taslağına çevirir (kart). Emir kaydedilmez;
    /// onaylanırsa yalnızca emir formu doldurulur.
    /// </summary>
    public static readonly string[] EmirOrnekleri = { EmirTaslagiAyiklayici.OrnekCumle, "THYAO 280'in altına düşerse 10 adet sat", "Bekleyen emirlerimi iptal et" };

    /// <summary>Arayüzde asistanın adı. Modelin adı yalnızca panelin altındaki küçük notta geçer.</summary>
    public const string GorunenAd = "Finans Asistanı";

    /// <summary>Panelin altındaki küçük not: hangi modelle çalıştığı gizlenmez, yalnızca öne çıkarılmaz.</summary>
    public const string ModelNotu = "Google Gemini ile çalışır";

    private const int Kenar = AnaForm.KenarBoslugu;   // diğer sekmelerle aynı kenar boşluğu
    private const int BalonArasi = 10;
    private const double BalonOrani = 0.72;   // balon en fazla alanın bu kadarı genişlikte

    // Yazı boyutları diğer sekmelerle aynı: grid hücresi 11 pt, başlık 12 pt kalın, küçük etiketler 9 pt.
    private static readonly Font MesajYazisi = new("Segoe UI", 11f);
    private static readonly Font YaziyorYazisi = new("Segoe UI", 11f, FontStyle.Italic);
    private static readonly Font KucukYazi = Yazilar.Etiket;
    private static readonly Font BaslikYazisi = Yazilar.BolumBasligi;
    private static readonly Font GostergeYazisi = new("Segoe UI", 10f, FontStyle.Bold);
    private static readonly Font DugmeYazisi = Yazilar.Govde;

    private readonly AsistanServisi _asistan;
    private readonly CancellationTokenSource _kapanis = new();

    private readonly XtraScrollableControl _mesajAlani;
    private readonly Panel _icerik;
    private readonly LabelControl _lblGosterge;
    private readonly MemoEdit _txtMesaj;
    private readonly SimpleButton _btnGonder;
    private readonly SimpleButton _btnTemizle;
    private readonly SimpleButton _btnDegerlendir;
    private readonly SimpleButton _btnYenidenDene;
    private readonly Func<string?> _seciliSembol;
    private readonly Action<EmirTaslagiKarti>? _taslagiFormaAktar;
    private readonly Func<EmirIptalKarti, Task>? _iptalEt;
    private readonly List<SimpleButton> _hazirDugmeler = new();
    private readonly GroupControl _grpHazirSorular;
    private readonly GroupBoxButton _btnHazirAcKapa;
    private readonly List<FlowLayoutPanel> _hazirSeritler = new();
    private readonly ArayuzTercihleri _tercihler = ArayuzTercihleri.Oku();
    private readonly System.Windows.Forms.Timer _tmrYaziyor = new() { Interval = 400 };

    /// <summary>Ekrandaki balonlar ve üstlerindeki "Siz · 14:05" etiketleri, sırayla.</summary>
    private readonly List<(LabelControl Ust, SohbetOgesi Balon)> _ogeler = new();
    private (LabelControl Ust, SohbetOgesi Balon)? _yaziyor;
    private int _noktaSayisi;
    private bool _bekleniyor;

    /// <summary>Ekrandaki sohbet her temizlendiğinde artar; gelen cevap eski sohbete aitse gösterilmez.</summary>
    private int _ekranSohbetNo;

    /// <summary>O an cevabı beklenen isteğin iptali (simülasyon değişince iptal edilir); istek yoksa null.</summary>
    private CancellationTokenSource? _istekIptali;

    /// <summary>Bekleme balonunun yazısı: "Veriler getiriliyor" ya da "Asistan yazıyor" (AsistanServisi bildirir).</summary>
    private string _yaziyorMetni = AsistanServisi.DurumYaziyor;

    private readonly Color _kullaniciZemini;
    private readonly Color _asistanZemini;
    private readonly Color _kartZemini;

    /// <param name="seciliSembol">Sağ paneldeki emir formunda seçili varlığın sembolü (seçili değilse null).</param>
    /// <param name="taslagiFormaAktar">
    /// Emir taslağı kartında "Onayla"ya basılınca çağrılır: taslağı sağdaki emir formuna yazar. Emir KAYDETMEZ;
    /// emri kullanıcı "Emir ver" ile kendisi verir. Verilmezse taslak yalnızca metin olarak gösterilir.
    /// </param>
    /// <param name="iptalEt">
    /// İptal kartında "İptal et"e basılınca çağrılır (AnaForm): emirleri Business katmanında iptal eder ve sonucu karta
    /// yazar. Asistan hiçbir emri kendisi iptal etmez. Verilmezse iptal isteğine yalnızca metin gösterilir.
    /// </param>
    public AsistanPaneli(AsistanServisi asistan, Func<string?> seciliSembol, Action<EmirTaslagiKarti>? taslagiFormaAktar = null,
        Func<EmirIptalKarti, Task>? iptalEt = null)
    {
        _iptalEt = iptalEt;
        _asistan = asistan;
        _seciliSembol = seciliSembol;
        _taslagiFormaAktar = taslagiFormaAktar;
        _kullaniciZemini = Tema.Karistir(Tema.Zemin, Tema.Vurgu, 0.38);
        _asistanZemini = Tema.Karistir(Tema.Zemin, Color.White, 0.09);
        _kartZemini = Tema.Karistir(Tema.Zemin, Color.White, 0.05);

        // ---- Üst şerit: başlık, aktif servis göstergesi, temizle ----
        var ust = new PanelControl { Dock = DockStyle.Top, Height = 44, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder, Padding = new Padding(Kenar, 6, Kenar, 6) };
        var baslik = new LabelControl { Text = GorunenAd, Dock = DockStyle.Left, AutoSizeMode = LabelAutoSizeMode.Horizontal };
        baslik.Appearance.Font = BaslikYazisi;
        baslik.Appearance.TextOptions.VAlignment = VertAlignment.Center;

        _btnTemizle = new SimpleButton { Text = "Sohbeti temizle", Dock = DockStyle.Right, Width = 130, ToolTip = "Ekrandaki ve bellekteki sohbeti siler." };
        _btnTemizle.Appearance.Font = DugmeYazisi;
        _btnTemizle.Click += (_, _) => SohbetiTemizle();

        _lblGosterge = new LabelControl { Dock = DockStyle.Right, AutoSizeMode = LabelAutoSizeMode.Horizontal, Padding = new Padding(0, 0, 12, 0) };
        _lblGosterge.Appearance.Font = GostergeYazisi;
        _lblGosterge.Appearance.TextOptions.VAlignment = VertAlignment.Center;

        _btnDegerlendir = new SimpleButton
        {
            Text = "Seçili varlığı değerlendir",
            Dock = DockStyle.Right,
            Width = 210,
            ToolTip = "Sağ paneldeki emir formunda seçili varlık için görünüm kartını (koddan hesaplanan analist görünümü,\n" +
                      "fiyat hedefi ve teknik görünüm), fiyat/pozisyon/alım etkisi özetini ve ABD hisselerinde son haberleri\n" +
                      "tek seferde getirir; ardından asistan değerleri açıklar.",
        };
        _btnDegerlendir.Appearance.Font = Yazilar.Govde;
        _btnDegerlendir.Click += async (_, _) => await SeciliVarligiDegerlendirAsync();

        // Yalnızca çevrimdışı yedekteyken görünür: çevrim içi asistana yeniden bağlanmayı dener (anahtar yeniden okunur).
        _btnYenidenDene = new SimpleButton
        {
            Text = "Yeniden dene",
            Dock = DockStyle.Right,
            Width = 110,
            Visible = false,
            ToolTip = $"API anahtarını (GEMINI_API_KEY) yeniden okur ve {GorunenAd}'na kısa bir deneme isteği atar.",
        };
        _btnYenidenDene.Appearance.Font = DugmeYazisi;
        _btnYenidenDene.Click += async (_, _) => await YenidenDeneAsync();

        // Dock sırası: son eklenen en sağa yerleşir →
        // [● Çevrimdışı yedek · 429 kota] [Yeniden dene] [Seçili varlığı değerlendir] [Sohbeti temizle]
        ust.Controls.Add(baslik);
        ust.Controls.Add(_lblGosterge);
        ust.Controls.Add(_btnYenidenDene);
        ust.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8, BackColor = Color.Transparent });
        ust.Controls.Add(_btnDegerlendir);
        ust.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8, BackColor = Color.Transparent });
        ust.Controls.Add(_btnTemizle);

        // ---- Sohbet geçmişi ----
        _mesajAlani = new XtraScrollableControl { Dock = DockStyle.Fill, AlwaysScrollActiveControlIntoView = false };
        _icerik = new Panel { Location = Point.Empty, BackColor = Color.Transparent };   // balonlar bunun içinde
        _mesajAlani.Controls.Add(_icerik);
        _mesajAlani.Resize += (_, _) => Yerlestir();

        // ---- Hazır sorular: kavramlar (genel bilgi), portföy (aktif simülasyonun özeti), piyasa (tüm kataloğun görünümü) ----
        // DevExpress GroupControl: başlığı "Hazır sorular", sağındaki başlık düğmesi (ok) paneli açıp kapatır.
        // GroupControl'ün kendi daraltma özelliği yok; kapalıyken şeritler gizlenir ve grup yalnızca başlık
        // yüksekliğine iner, boşalan yeri Dock = Fill olan sohbet alanı alır.
        _grpHazirSorular = new GroupControl
        {
            Text = "Hazır sorular",
            Dock = DockStyle.Bottom,
            CustomHeaderButtonsLocation = GroupElementLocation.AfterText,   // ok düğmesi başlığın sağında
        };
        _grpHazirSorular.AppearanceCaption.Font = KucukYazi;
        _grpHazirSorular.AppearanceCaption.ForeColor = Tema.IkincilMetin;
        _btnHazirAcKapa = new GroupBoxButton { Style = ButtonStyle.PushButton };
        _btnHazirAcKapa.Appearance.Font = DugmeYazisi;
        _grpHazirSorular.CustomHeaderButtons.Add(_btnHazirAcKapa);
        _grpHazirSorular.CustomButtonClick += (_, _) => HazirSorulariAcKapa(!_tercihler.HazirSorularAcik);
        _grpHazirSorular.Layout += (_, _) => HazirSorularYuksekliginiAyarla();   // ilk yerleşimde ve genişlik değişince

        // Dock = Top: ilk eklenen en altta kalır, bu yüzden ters sırayla eklenir → Kavramlar en üstte.
        foreach (var serit in new[]
                 {
                     HazirSoruSeridi("Emir ver", EmirOrnekleri),
                     HazirSoruSeridi("Piyasa", PiyasaSorulari),
                     HazirSoruSeridi("Portföyüm", PortfoySorulari),
                     HazirSoruSeridi("Kavramlar", HazirSorular),
                 })
        {
            serit.SizeChanged += (_, _) => HazirSorularYuksekliginiAyarla();   // dar pencerede satır kayınca
            _hazirSeritler.Add(serit);
            _grpHazirSorular.Controls.Add(serit);
        }

        // ---- Mesaj kutusu + Gönder ----
        var girdiSatiri = new PanelControl { Dock = DockStyle.Bottom, Height = 74, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder, Padding = new Padding(Kenar, 6, Kenar, 6) };
        _txtMesaj = new MemoEdit { Dock = DockStyle.Fill };
        _txtMesaj.Properties.Appearance.Font = MesajYazisi;
        _txtMesaj.Properties.MaxLength = AsistanServisi.EnUzunSoru;
        _txtMesaj.Properties.ScrollBars = ScrollBars.None;
        _txtMesaj.Properties.NullValuePrompt =
            $"Bir kavram, portföyünüz ya da bir emir yazın (örn. {EmirTaslagiAyiklayici.OrnekCumle})… (Enter gönderir, Shift+Enter yeni satır)";
        _txtMesaj.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.SuppressKeyPress = true;   // kutuya yeni satır eklenmesin
                await GonderAsync(_txtMesaj.Text);
            }
        };
        _btnGonder = new SimpleButton { Text = "Gönder", Dock = DockStyle.Right, Width = 110 };
        // Sekmenin birincil eylemi: "Emir ver" düğmesiyle aynı yazı ve skin'in Primary dolgusu.
        _btnGonder.Appearance.Font = Yazilar.BirincilDugme;
        _btnGonder.Appearance.BackColor = DevExpress.LookAndFeel.DXSkinColors.FillColors.Primary;
        _btnGonder.Appearance.Options.UseBackColor = true;
        _btnGonder.Click += async (_, _) => await GonderAsync(_txtMesaj.Text);
        var aralik = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = Color.Transparent };
        girdiSatiri.Controls.Add(_txtMesaj);
        girdiSatiri.Controls.Add(aralik);
        girdiSatiri.Controls.Add(_btnGonder);

        // ---- Sabit not ----
        var not = new LabelControl
        {
            Text = "Yapay zeka yatırım tavsiyesi vermez. Eğitim amaçlıdır.",
            Dock = DockStyle.Bottom,
            AutoSizeMode = LabelAutoSizeMode.None,
            Height = 26,
            Padding = new Padding(Kenar, 0, Kenar, 4),
        };
        not.Appearance.Font = new Font("Segoe UI", 9f, FontStyle.Bold);   // alt çubuktaki uyarıyla aynı
        not.Appearance.ForeColor = Tema.Uyari;
        not.Appearance.TextOptions.VAlignment = VertAlignment.Center;

        // ---- Model notu: panelin en altında, küçük puntoyla ----
        var modelNotu = new LabelControl
        {
            Text = ModelNotu,
            Dock = DockStyle.Bottom,
            AutoSizeMode = LabelAutoSizeMode.None,
            Height = 18,
            Padding = new Padding(Kenar, 0, Kenar, 4),
        };
        modelNotu.Appearance.Font = new Font("Segoe UI", 8f);
        modelNotu.Appearance.ForeColor = Tema.IkincilMetin;
        modelNotu.Appearance.TextOptions.VAlignment = VertAlignment.Center;

        // Dock sırası: son eklenen önce yerleşir → üst şerit en üstte, model notu en altta, sohbet kalan alanda.
        Controls.Add(_mesajAlani);
        Controls.Add(_grpHazirSorular);   // mesaj kutusunun hemen üstünde
        Controls.Add(girdiSatiri);
        Controls.Add(not);
        Controls.Add(modelNotu);
        Controls.Add(ust);

        HazirSorulariAcKapa(_tercihler.HazirSorularAcik, kaydet: false);   // son oturumdaki durum

        _tmrYaziyor.Tick += (_, _) => YaziyorAnimasyonu();

        GostergeyiGuncelle();
        KarsilamaEkle();
    }

    /// <summary>Hazır sorular panelini açar ya da kapatır; durum tercih dosyasına yazılır.</summary>
    private void HazirSorulariAcKapa(bool acik, bool kaydet = true)
    {
        foreach (var serit in _hazirSeritler)
            serit.Visible = acik;
        _btnHazirAcKapa.Caption = acik ? "▼" : "▲";   // ▼: aşağı indir (kapat), ▲: yukarı aç
        _btnHazirAcKapa.ToolTip = acik ? "Hazır soruları gizle" : "Hazır soruları göster";
        HazirSorularYuksekliginiAyarla();

        if (kaydet && _tercihler.HazirSorularAcik != acik)
        {
            _tercihler.HazirSorularAcik = acik;
            _tercihler.Kaydet();
        }
    }

    /// <summary>Grup yüksekliği = başlık + (açıksa) şeritlerin toplam yüksekliği.</summary>
    private void HazirSorularYuksekliginiAyarla()
    {
        int baslik = _grpHazirSorular.Height - _grpHazirSorular.DisplayRectangle.Height;
        int icerik = _hazirSeritler.Where(s => s.Visible).Sum(s => s.Height);
        int yeni = baslik + icerik;
        if (_grpHazirSorular.Height != yeni)
            _grpHazirSorular.Height = yeni;
    }

    /// <summary>Pencere kapanırken bekleyen isteği iptal eder.</summary>
    public void IptalEt() => _kapanis.Cancel();

    /// <summary>
    /// Başında küçük bir etiket olan hazır soru şeridi. Dar pencerede düğmeler alt satıra kayar
    /// (AutoSize + WrapContents), hiçbiri kesilmez.
    /// </summary>
    private FlowLayoutPanel HazirSoruSeridi(string baslik, IEnumerable<string> sorular)
    {
        var serit = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(Kenar - 3, 4, Kenar, 0),
            BackColor = Color.Transparent,
        };

        var etiket = new LabelControl { Text = baslik, AutoSizeMode = LabelAutoSizeMode.None, Size = new Size(78, 32), Margin = new Padding(3, 0, 4, 4) };
        etiket.Appearance.Font = KucukYazi;
        etiket.Appearance.ForeColor = Tema.IkincilMetin;
        etiket.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        serit.Controls.Add(etiket);

        foreach (string soru in sorular)
        {
            var dugme = new SimpleButton { Text = soru, AutoSize = true, Height = 32, Margin = new Padding(3, 0, 6, 4) };
            dugme.Appearance.Font = DugmeYazisi;
            dugme.Click += async (_, _) => await GonderAsync(soru);
            _hazirDugmeler.Add(dugme);
            serit.Controls.Add(dugme);
        }
        return serit;
    }

    // ================= Gönderme =================

    /// <summary>"Seçili varlığı değerlendir": sağ paneldeki varlık için özet + haber + analist görünümü tek seferde.</summary>
    private async Task SeciliVarligiDegerlendirAsync()
    {
        if (_bekleniyor)
            return;
        if (_seciliSembol() is not { } sembol)
        {
            BalonEkle("Önce sağ paneldeki emir formundan bir varlık seçin; asistan o varlığın verilerini getirsin.",
                kullanicininMi: false, ustYazi: "Uyarı", yaziRengi: Tema.Uyari);
            return;
        }
        await GonderAsync(AsistanServisi.DegerlendirmeSorusu(sembol), degerlendirilecek: sembol);
    }

    /// <param name="degerlendirilecek">Düğmeden geldiyse varlığın sembolü; soru yine sohbete yazılır.</param>
    private async Task GonderAsync(string metin, string? degerlendirilecek = null)
    {
        if (_bekleniyor || string.IsNullOrWhiteSpace(metin))
            return;

        string soru = metin.Trim();
        int sohbetNo = _ekranSohbetNo;   // cevap gelmeden sohbet sıfırlanırsa (simülasyon değişti) cevap gösterilmez
        using var istek = CancellationTokenSource.CreateLinkedTokenSource(_kapanis.Token);
        _istekIptali = istek;
        _txtMesaj.Text = "";
        MesajEkle(SohbetMesaji.Kullanicidan(soru));
        BeklemeyiAyarla(true);

        // Asistan veri çekerken "Veriler getiriliyor...", modeli beklerken "Asistan yazıyor..." gösterilir.
        // Progress, bildirimi arayüz iş parçacığına taşır.
        var durum = new Progress<string>(d => _yaziyorMetni = d);

        try
        {
            var cevap = degerlendirilecek is null   // arayüz donmaz; istek arkada sürer
                ? await _asistan.SorAsync(soru, istek.Token, durum)
                : await _asistan.VarlikDegerlendirAsync(degerlendirilecek, istek.Token, durum);
            if (IsDisposed || sohbetNo != _ekranSohbetNo)
                return;
            BeklemeyiAyarla(false);
            if (cevap.EmirTaslagi is { OnayBekliyor: true } taslak && _taslagiFormaAktar is not null)
            {
                // Emir taslağı: onay düğmeli ayrı kart (sohbet balonunda kaybolmaz). Emir kaydedilmemiştir.
                OgeEkle($"Asistan · {KaynakAdi(cevap.Kaynak)} · {cevap.Zaman:HH:mm}", new EmirTaslagiKarti(taslak, _taslagiFormaAktar, _kartZemini));
                return;
            }
            if (cevap.IptalTaslagi is { OnayBekliyor: true } iptalTaslagi && _iptalEt is not null)
            {
                // İptal taslağı: eşleşen bekleyen emirler + "İptal et" düğmesi. Hiçbir emir iptal edilmemiştir.
                OgeEkle($"Asistan · {KaynakAdi(cevap.Kaynak)} · {cevap.Zaman:HH:mm}", new EmirIptalKarti(iptalTaslagi, _iptalEt, _kartZemini));
                return;
            }
            KartlariEkle(cevap);   // önce koddan hesaplanan kart, sonra asistanın açıklaması
            MesajEkle(cevap);      // emir anlaşılamadıysa bu, asistanın netleştirme sorusudur (hata değil)
            HaberleriEkle(cevap);
        }
        catch (OperationCanceledException)
        {
            // Pencere kapanıyor ya da simülasyon değişti (SohbetSifirlandiException): ekrana dokunmadan çık.
            // Simülasyon değiştiyse bekleme balonunu SimulasyonDegisti zaten kaldırdı.
        }
        catch (Exception ex)
        {
            // GeminiServisi ağ/kota/zaman aşımı hatalarını zaten yedeğe çevirir; buraya yalnızca doğrulama
            // hatası (GecersizSoruException) ya da beklenmeyen bir hata gelir. Uygulama çökmez.
            if (IsDisposed || _kapanis.IsCancellationRequested || sohbetNo != _ekranSohbetNo)
                return;
            BeklemeyiAyarla(false);
            string mesaj = ex is LidyaException ? ex.Message : $"Beklenmeyen bir hata oluştu: {ex.Message}";
            BalonEkle(mesaj, kullanicininMi: false, ustYazi: "Uyarı", yaziRengi: Tema.Zarar);
        }
        finally
        {
            if (ReferenceEquals(_istekIptali, istek))
                _istekIptali = null;
            if (!IsDisposed)
            {
                GostergeyiGuncelle();
                _txtMesaj.Focus();
            }
        }
    }

    /// <summary>Cevap beklenirken "yazıyor..." balonu görünür, gönderme düğmeleri kapanır; mesaj kutusu açık kalır.</summary>
    private void BeklemeyiAyarla(bool bekleniyor)
    {
        _bekleniyor = bekleniyor;
        _btnGonder.Enabled = !bekleniyor;
        _btnTemizle.Enabled = !bekleniyor;
        _btnDegerlendir.Enabled = !bekleniyor;
        _btnYenidenDene.Enabled = !bekleniyor;
        foreach (var dugme in _hazirDugmeler)
            dugme.Enabled = !bekleniyor;

        if (bekleniyor)
        {
            _noktaSayisi = 0;
            _yaziyorMetni = AsistanServisi.DurumYaziyor;
            _yaziyor = BalonEkle(_yaziyorMetni, kullanicininMi: false, ustYazi: "Asistan", yaziRengi: Tema.IkincilMetin,
                yazi: YaziyorYazisi, olcumMetni: AsistanServisi.DurumVerilerGetiriliyor + "...");   // en uzun hâline göre boyutlanır
            _tmrYaziyor.Start();
        }
        else
        {
            _tmrYaziyor.Stop();
            if (_yaziyor is { } y)
            {
                _ogeler.Remove(y);
                _icerik.Controls.Remove(y.Ust);
                _icerik.Controls.Remove(y.Balon);
                y.Ust.Dispose();
                y.Balon.Dispose();
                _yaziyor = null;
                Yerlestir();
            }
        }
    }

    private void YaziyorAnimasyonu()
    {
        if (_yaziyor is not { } y)
            return;
        _noktaSayisi = (_noktaSayisi + 1) % 4;
        y.Balon.Text = _yaziyorMetni + new string('.', _noktaSayisi);
    }

    // ================= Gösterge =================

    /// <summary>
    /// "● Finans Asistanı" (yeşil) veya "● Çevrimdışı yedek · 429 kota" (sarı): yedekteyken kısa sebep göstergenin yanında,
    /// ayrıntısı ve saati ipucunda görünür.
    /// </summary>
    private void GostergeyiGuncelle()
    {
        bool gemini = _asistan.AktifKaynak == GeminiServisi.Ad;
        var servis = _asistan.Servis as GeminiServisi;
        var neden = gemini ? null : _asistan.YedekNedeni;

        _lblGosterge.Text = "● " + KaynakAdi(_asistan.AktifKaynak) + (neden is null ? "" : " · " + neden.KisaMetin);
        _lblGosterge.Appearance.ForeColor = gemini ? Tema.Kar : Tema.Uyari;
        _lblGosterge.ToolTip = gemini
            ? $"Cevaplar çevrim içi {GorunenAd}'ndan geliyor (model: {servis?.Model})."
            : "Cevaplar internete çıkmadan, hazır şablonlardan geliyor."
              + (neden is null ? "" : $"\nNeden ({neden.Zaman.ToLocalTime():HH:mm:ss}): {neden.Ayrinti}");
        _btnYenidenDene.Visible = !gemini && servis is not null;
    }

    /// <summary>Servisin iç adını ("Gemini") arayüzdeki ada çevirir; "Çevrimdışı yedek" olduğu gibi kalır.</summary>
    private static string KaynakAdi(string? kaynak) => kaynak == GeminiServisi.Ad ? GorunenAd : kaynak ?? "";

    /// <summary>"Yeniden dene": çevrim içi asistana bağlanmayı dener; sonucu gösterge ve kısa bir balonla bildirir.</summary>
    private async Task YenidenDeneAsync()
    {
        if (_bekleniyor)
            return;
        _btnYenidenDene.Enabled = false;
        _btnYenidenDene.Text = "Deneniyor…";
        try
        {
            bool basarili = await _asistan.YenidenDeneAsync(_kapanis.Token);
            if (IsDisposed)
                return;
            if (basarili)
                BalonEkle($"{GorunenAd}'na yeniden bağlanıldı; cevaplar artık çevrim içi gelecek.", kullanicininMi: false,
                    ustYazi: "Bağlantı", yaziRengi: Tema.Kar);
            else if (_asistan.YedekNedeni is { } neden)
                BalonEkle($"Gemini'ye bağlanılamadı ({neden.KisaMetin}): {neden.Ayrinti}", kullanicininMi: false,
                    ustYazi: "Bağlantı", yaziRengi: Tema.Uyari);
        }
        catch (OperationCanceledException)
        {
            // Pencere kapanıyor.
        }
        finally
        {
            if (!IsDisposed)
            {
                _btnYenidenDene.Text = "Yeniden dene";
                _btnYenidenDene.Enabled = true;
                GostergeyiGuncelle();
            }
        }
    }

    // ================= Balonlar =================

    private void KarsilamaEkle() => BalonEkle(
        "Merhaba! Emir türleri, komisyon ve temel finans kavramlarını açıklayabilirim; aktif simülasyonunun " +
        "dağılımını, kâr/zararını ve bekleyen emirlerini de özetleyebilirim. Bir varlığı sorarsan (ör. \"AAPL alayım mı?\") " +
        "ya da \"Seçili varlığı değerlendir\"e basarsan fiyat, pozisyon, haber ve analist verilerini getiririm. " +
        $"Bir emri kendi cümlenle de yazabilirsin (ör. \"{EmirTaslagiAyiklayici.OrnekCumle}\"): taslağını çıkarırım, " +
        "onaylarsan emir formunu doldururum; emri \"Emir ver\" ile sen verirsin. " +
        "\"THYAO emrimi iptal et\" dersen eşleşen bekleyen emirleri listelerim; iptal için \"İptal et\"e sen basarsın. " +
        "Alım-satım tavsiyesi vermem ve fiyat tahmini yapmam.",
        kullanicininMi: false, ustYazi: "Asistan", yaziRengi: Tema.Metin);

    private void MesajEkle(SohbetMesaji mesaj)
    {
        bool kullanici = mesaj.Rol == SohbetRolu.Kullanici;
        string veri = string.Join("", new[]
        {
            mesaj.PortfoyVerisiKullanildi ? " · portföy verisiyle" : "",
            mesaj.PiyasaVerisiKullanildi ? " · piyasa verisiyle" : "",
            mesaj.Varliklar is { Count: > 0 } v ? $" · {string.Join(", ", v)} verisiyle" : "",
        });
        string ustYazi = kullanici
            ? $"Siz · {mesaj.Zaman:HH:mm}"
            : $"Asistan · {KaynakAdi(mesaj.Kaynak)}{veri} · {mesaj.Zaman:HH:mm}";
        string metin = kullanici ? mesaj.Metin : SohbetMetni.Temizle(mesaj.Metin);
        BalonEkle(metin, kullanici, ustYazi, Tema.Metin);
    }

    /// <summary>
    /// Cevapta kullanılan haber başlıkları ayrı bir balonda, kaynak ve tarihleriyle listelenir
    /// (model atlasa bile kullanıcı neye dayanıldığını görür). Haber listelenemeyen varlık için durum satırı yazılır:
    /// "Bu dönemde haber bulunamadı" (liste boş) ya da "Haberlere ulaşılamadı: neden" (erişim hatası).
    /// İkisi de yoksa balon eklenmez.
    /// </summary>
    private void HaberleriEkle(SohbetMesaji cevap)
    {
        var haberler = cevap.Haberler ?? [];
        var notlar = cevap.HaberNotlari ?? [];
        if (haberler.Count == 0 && notlar.Count == 0)
            return;

        var satirlar = haberler
            .GroupBy(h => h.Sembol)
            .SelectMany(g => new[] { $"{g.Key} — son {FinnhubSirketVerisiKaynagi.HaberGunSayisi} gün:" }
                .Concat(g.Select(h => $"• {h.ZamanUtc.ToLocalTime():dd.MM.yyyy} · {h.Kaynak} — {h.Baslik}")))
            .Concat(notlar);   // "AAPL: Bu dönemde haber bulunamadı" / "AAPL: Haberlere ulaşılamadı: neden"
        bool hataVar = notlar.Any(n => !n.EndsWith(VarlikOzetiUreticisi.HaberBulunamadiMetni, StringComparison.Ordinal));
        BalonEkle(string.Join(Environment.NewLine, satirlar), kullanicininMi: false,
            ustYazi: $"Haber başlıkları · kaynak: {FinnhubSirketVerisiKaynagi.Kaynak} · yorum değildir",
            yaziRengi: hataVar ? Tema.Uyari : Tema.Metin);
    }

    private (LabelControl, SohbetOgesi) BalonEkle(string metin, bool kullanicininMi, string ustYazi, Color yaziRengi,
        Font? yazi = null, string? olcumMetni = null)
    {
        Color zemin = kullanicininMi ? _kullaniciZemini : _asistanZemini;
        // Metin balon zemininde okunmuyorsa (WCAG 4,5:1) beyaza çekilir.
        if (Tema.Kontrast(yaziRengi, zemin) < 4.5)
            yaziRengi = Color.White;

        var balon = new SohbetBalonu(metin, kullanicininMi, yazi ?? MesajYazisi, zemin, yaziRengi) { OlcumMetni = olcumMetni };
        return OgeEkle(ustYazi, balon);
    }

    /// <summary>
    /// Görünüm kartını sohbete ekler (asistanın açıklamasından ÖNCE). Değerler koddan gelir; kart yalnızca gösterir.
    /// </summary>
    private void KartlariEkle(SohbetMesaji cevap)
    {
        foreach (var kart in cevap.Kartlar ?? [])
            OgeEkle($"Görünüm · {kart.Sembol} · bilgi amaçlıdır", new GorunumKartiKontrolu(kart, _kartZemini));
        // Risk sorusu: halka + çubuk grafik. Asistanın metni (Gemini ya da koddan özet) aynı rakamlarla hemen altında.
        if (cevap.Risk is { } risk)
            OgeEkle("Risk dağılımı · koddan hesaplandı · bilgi amaçlıdır", new RiskGrafigiKarti(risk, _kartZemini));
    }

    /// <summary>Her öğe (balon ya da kart) üstünde küçük bir etiketle eklenir; yerleşim öğenin türünü bilmez.</summary>
    private (LabelControl, SohbetOgesi) OgeEkle(string ustYazi, SohbetOgesi oge)
    {
        var ust = new LabelControl { Text = ustYazi, AutoSizeMode = LabelAutoSizeMode.Horizontal };
        ust.Appearance.Font = KucukYazi;
        ust.Appearance.ForeColor = Tema.IkincilMetin;

        _icerik.Controls.Add(ust);
        _icerik.Controls.Add(oge);
        var ikili = (ust, oge);
        _ogeler.Add(ikili);
        Yerlestir();
        YeniMesajaKaydir(ust, oge);
        return ikili;
    }

    /// <summary>
    /// Balonları iç panelde alttan alta dizer: kullanıcınınkiler sağa, asistanınkiler sola yaslı.
    /// Konumlar iç panele göredir ve kaydırmadan bağımsızdır; kaydırmayı yalnızca dış alan (_mesajAlani) yapar.
    /// İç panelin yüksekliği içeriğin yüksekliğidir, böylece kaydırma çubuğu tüm sohbeti kapsar.
    /// </summary>
    private void Yerlestir()
    {
        int alanGenisligi = _mesajAlani.ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
        int genislik = alanGenisligi - 2 * Kenar;
        if (genislik <= 50)
            return;
        int enGenis = (int)(genislik * BalonOrani);

        _icerik.SuspendLayout();
        int y = Kenar;
        foreach (var (ust, balon) in _ogeler)
        {
            // Kartlar (görünüm, emir taslağı) daha geniş yer alır (en az 640 px, alan izin verdikçe).
            balon.Size = balon.BoyutHesapla(balon is GorunumKartiKontrolu or EmirTaslagiKarti or EmirIptalKarti or RiskGrafigiKarti ? Math.Min(genislik, Math.Max(enGenis, 640)) : enGenis);
            int x = balon.KullanicininMi ? Kenar + genislik - balon.Width : Kenar;
            int ustX = balon.KullanicininMi ? Kenar + genislik - ust.Width : Kenar + 2;

            ust.Location = new Point(ustX, y);
            y += ust.Height + 3;
            balon.Location = new Point(x, y);
            y += balon.Height + BalonArasi;
        }
        _icerik.Size = new Size(alanGenisligi, y + Kenar);
        _icerik.ResumeLayout();
    }

    /// <summary>
    /// Yeni mesaj görünsün: sığıyorsa sohbetin en altına, alandan uzunsa okumaya başından başlansın diye
    /// mesajın üst satırına kaydırır.
    /// </summary>
    private void YeniMesajaKaydir(LabelControl ust, SohbetOgesi balon)
    {
        int gorunen = _mesajAlani.ClientSize.Height;
        int mesajYuksekligi = balon.Bottom - ust.Top + Kenar;
        int hedef = mesajYuksekligi <= gorunen
            ? _icerik.Height - gorunen   // en alt
            : ust.Top - Kenar;           // uzun mesajın başı
        _mesajAlani.AutoScrollPosition = new Point(0, Math.Max(0, hedef));
    }

    private void SohbetiTemizle()
    {
        _asistan.Temizle();
        EkraniTemizle();
        KarsilamaEkle();
    }

    /// <summary>
    /// Aktif simülasyon değişti (geçiş, yeni simülasyon, açık simülasyonun silinmesi): eski sohbetteki portföy rakamları
    /// ve onaylanmamış emir taslağı kartları başka bir hesaba ait. Beklenen cevap iptal edilir, ekran ve Gemini'ye
    /// giden geçmiş sıfırlanır, karşılama mesajı ve "Simülasyon değişti: ..." satırı yeniden gösterilir.
    /// </summary>
    public void SimulasyonDegisti(string simulasyonAdi)
    {
        _istekIptali?.Cancel();
        BeklemeyiAyarla(false);
        _asistan.SimulasyonDegisti();
        EkraniTemizle();
        KarsilamaEkle();
        BalonEkle($"Simülasyon değişti: {simulasyonAdi}", kullanicininMi: false, ustYazi: "Bilgi", yaziRengi: Tema.IkincilMetin);
        GostergeyiGuncelle();
    }

    /// <summary>Ekrandaki tüm balonları ve kartları (taslak kartları dahil) kaldırır.</summary>
    private void EkraniTemizle()
    {
        _ekranSohbetNo++;
        foreach (var (ust, balon) in _ogeler)
        {
            ust.Dispose();
            balon.Dispose();
        }
        _ogeler.Clear();
        _icerik.Controls.Clear();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _kapanis.Cancel();
            _tmrYaziyor.Dispose();
        }
        base.Dispose(disposing);
    }
}
