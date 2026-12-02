using DevExpress.Utils;
using DevExpress.XtraEditors;
using PortfolioSim.Business.YapayZeka;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.UI.Sunum;

namespace PortfolioSim.UI;

/// <summary>
/// "Asistan" sekmesi: finans kavramlarını açıklayan yapay zeka sohbeti.
/// İş mantığı içermez; soruyu AsistanServisi'ne iletir, cevabı balon olarak gösterir.
///
///   ┌ Başlık ........................................ ● Gemini  [Sohbeti temizle] ┐
///   │ (asistan balonu, solda)                                                     │
///   │                                              (kullanıcı balonu, sağda)      │
///   │ Asistan yazıyor...                                                          │
///   ├ [Limit emri nedir?] [Stop emri ne işe yarar?] [Komisyon nasıl hesaplanıyor?] ┤
///   ├ [ mesaj kutusu (Enter gönderir, Shift+Enter yeni satır) ]         [Gönder]   ┤
///   └ Yapay zeka yatırım tavsiyesi vermez. Eğitim amaçlıdır.                       ┘
///
/// Donmama: cevap "await" ile beklenir; istek arka planda sürerken arayüz çalışmaya devam eder.
/// Sohbet yalnızca bellektedir (AsistanServisi), veritabanına yazılmaz.
/// </summary>
public sealed class AsistanPaneli : XtraUserControl
{
    public static readonly string[] HazirSorular = { "Limit emri nedir?", "Stop emri ne işe yarar?", "Komisyon nasıl hesaplanıyor?" };

    private const int Kenar = 14;
    private const int BalonArasi = 10;
    private const double BalonOrani = 0.72;   // balon en fazla alanın bu kadarı genişlikte

    // Yazı boyutları diğer sekmelerle aynı: grid hücresi 11 pt, başlık 12 pt kalın, küçük etiketler 9 pt.
    private static readonly Font MesajYazisi = new("Segoe UI", 11f);
    private static readonly Font YaziyorYazisi = new("Segoe UI", 11f, FontStyle.Italic);
    private static readonly Font KucukYazi = new("Segoe UI", 9f);
    private static readonly Font BaslikYazisi = new("Segoe UI", 12f, FontStyle.Bold);
    private static readonly Font GostergeYazisi = new("Segoe UI", 10f, FontStyle.Bold);
    private static readonly Font DugmeYazisi = new("Segoe UI", 10f);

    private readonly AsistanServisi _asistan;
    private readonly CancellationTokenSource _kapanis = new();

    private readonly XtraScrollableControl _mesajAlani;
    private readonly LabelControl _lblGosterge;
    private readonly MemoEdit _txtMesaj;
    private readonly SimpleButton _btnGonder;
    private readonly SimpleButton _btnTemizle;
    private readonly List<SimpleButton> _hazirDugmeler = new();
    private readonly System.Windows.Forms.Timer _tmrYaziyor = new() { Interval = 400 };

    /// <summary>Ekrandaki balonlar ve üstlerindeki "Siz · 14:05" etiketleri, sırayla.</summary>
    private readonly List<(LabelControl Ust, SohbetBalonu Balon)> _ogeler = new();
    private (LabelControl Ust, SohbetBalonu Balon)? _yaziyor;
    private int _noktaSayisi;
    private bool _bekleniyor;

    private readonly Color _kullaniciZemini;
    private readonly Color _asistanZemini;

    public AsistanPaneli(AsistanServisi asistan)
    {
        _asistan = asistan;
        _kullaniciZemini = Tema.Karistir(Tema.Zemin, Tema.Vurgu, 0.38);
        _asistanZemini = Tema.Karistir(Tema.Zemin, Color.White, 0.09);

        // ---- Üst şerit: başlık, aktif servis göstergesi, temizle ----
        var ust = new PanelControl { Dock = DockStyle.Top, Height = 44, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder, Padding = new Padding(Kenar, 6, Kenar, 6) };
        var baslik = new LabelControl { Text = "Finans asistanı", Dock = DockStyle.Left, AutoSizeMode = LabelAutoSizeMode.Horizontal };
        baslik.Appearance.Font = BaslikYazisi;
        baslik.Appearance.TextOptions.VAlignment = VertAlignment.Center;

        _btnTemizle = new SimpleButton { Text = "Sohbeti temizle", Dock = DockStyle.Right, Width = 130, ToolTip = "Ekrandaki ve bellekteki sohbeti siler." };
        _btnTemizle.Appearance.Font = DugmeYazisi;
        _btnTemizle.Click += (_, _) => SohbetiTemizle();

        _lblGosterge = new LabelControl { Dock = DockStyle.Right, AutoSizeMode = LabelAutoSizeMode.Horizontal, Padding = new Padding(0, 0, 12, 0) };
        _lblGosterge.Appearance.Font = GostergeYazisi;
        _lblGosterge.Appearance.TextOptions.VAlignment = VertAlignment.Center;

        ust.Controls.Add(baslik);
        ust.Controls.Add(_lblGosterge);
        ust.Controls.Add(_btnTemizle);

        // ---- Sohbet geçmişi ----
        _mesajAlani = new XtraScrollableControl { Dock = DockStyle.Fill, AlwaysScrollActiveControlIntoView = false, AutoScrollMargin = new Size(0, Kenar) };
        _mesajAlani.Resize += (_, _) => Yerlestir();

        // ---- Hazır sorular ----
        var hazirSerit = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(Kenar - 3, 6, Kenar, 2), WrapContents = false, BackColor = Color.Transparent };
        foreach (string soru in HazirSorular)
        {
            var dugme = new SimpleButton { Text = soru, AutoSize = true, Height = 32, Margin = new Padding(3, 0, 6, 0) };
            dugme.Appearance.Font = DugmeYazisi;
            dugme.Click += async (_, _) => await GonderAsync(soru);
            _hazirDugmeler.Add(dugme);
            hazirSerit.Controls.Add(dugme);
        }

        // ---- Mesaj kutusu + Gönder ----
        var girdiSatiri = new PanelControl { Dock = DockStyle.Bottom, Height = 74, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder, Padding = new Padding(Kenar, 6, Kenar, 6) };
        _txtMesaj = new MemoEdit { Dock = DockStyle.Fill };
        _txtMesaj.Properties.Appearance.Font = MesajYazisi;
        _txtMesaj.Properties.MaxLength = AsistanServisi.EnUzunSoru;
        _txtMesaj.Properties.ScrollBars = ScrollBars.None;
        _txtMesaj.Properties.NullValuePrompt = "Bir finans kavramı sorun… (Enter gönderir, Shift+Enter yeni satır)";
        _txtMesaj.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.SuppressKeyPress = true;   // kutuya yeni satır eklenmesin
                await GonderAsync(_txtMesaj.Text);
            }
        };
        _btnGonder = new SimpleButton { Text = "Gönder", Dock = DockStyle.Right, Width = 110 };
        _btnGonder.Appearance.Font = new Font("Segoe UI", 10f, FontStyle.Bold);   // "Emir ver" düğmesiyle aynı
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

        // Dock sırası: son eklenen önce yerleşir → üst şerit en üstte, not en altta, sohbet kalan alanda.
        Controls.Add(_mesajAlani);
        Controls.Add(hazirSerit);
        Controls.Add(girdiSatiri);
        Controls.Add(not);
        Controls.Add(ust);

        _tmrYaziyor.Tick += (_, _) => YaziyorAnimasyonu();

        GostergeyiGuncelle();
        KarsilamaEkle();
    }

    /// <summary>Pencere kapanırken bekleyen isteği iptal eder.</summary>
    public void IptalEt() => _kapanis.Cancel();

    // ================= Gönderme =================

    private async Task GonderAsync(string metin)
    {
        if (_bekleniyor || string.IsNullOrWhiteSpace(metin))
            return;

        string soru = metin.Trim();
        _txtMesaj.Text = "";
        MesajEkle(SohbetMesaji.Kullanicidan(soru));
        BeklemeyiAyarla(true);

        try
        {
            var cevap = await _asistan.SorAsync(soru, _kapanis.Token);   // arayüz donmaz; istek arkada sürer
            if (IsDisposed)
                return;
            BeklemeyiAyarla(false);
            MesajEkle(cevap);
        }
        catch (OperationCanceledException)
        {
            // Pencere kapanıyor: ekrana dokunmadan çık.
        }
        catch (Exception ex)
        {
            // GeminiServisi ağ/kota/zaman aşımı hatalarını zaten yedeğe çevirir; buraya yalnızca doğrulama
            // hatası (GecersizSoruException) ya da beklenmeyen bir hata gelir. Uygulama çökmez.
            if (IsDisposed || _kapanis.IsCancellationRequested)
                return;
            BeklemeyiAyarla(false);
            string mesaj = ex is PortfoySimException ? ex.Message : $"Beklenmeyen bir hata oluştu: {ex.Message}";
            BalonEkle(mesaj, kullanicininMi: false, ustYazi: "Uyarı", yaziRengi: Tema.Zarar);
        }
        finally
        {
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
        foreach (var dugme in _hazirDugmeler)
            dugme.Enabled = !bekleniyor;

        if (bekleniyor)
        {
            _noktaSayisi = 0;
            _yaziyor = BalonEkle("Asistan yazıyor", kullanicininMi: false, ustYazi: "Asistan", yaziRengi: Tema.IkincilMetin,
                yazi: YaziyorYazisi, olcumMetni: "Asistan yazıyor...");   // en uzun hâline göre boyutlanır
            _tmrYaziyor.Start();
        }
        else
        {
            _tmrYaziyor.Stop();
            if (_yaziyor is { } y)
            {
                _ogeler.Remove(y);
                _mesajAlani.Controls.Remove(y.Ust);
                _mesajAlani.Controls.Remove(y.Balon);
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
        y.Balon.Text = "Asistan yazıyor" + new string('.', _noktaSayisi);
    }

    // ================= Gösterge =================

    /// <summary>"● Gemini" (yeşil) veya "● Çevrimdışı yedek" (sarı); ipucunda model ya da yedeğe düşme nedeni.</summary>
    private void GostergeyiGuncelle()
    {
        bool gemini = _asistan.AktifKaynak == GeminiServisi.Ad;
        _lblGosterge.Text = "● " + _asistan.AktifKaynak;
        _lblGosterge.Appearance.ForeColor = gemini ? Tema.Kar : Tema.Uyari;

        var servis = _asistan.Servis as GeminiServisi;
        _lblGosterge.ToolTip = gemini
            ? $"Cevaplar Google Gemini'den geliyor (model: {servis?.Model})."
            : "Cevaplar internete çıkmadan, hazır şablonlardan geliyor."
              + (servis?.SonHata is { } neden ? $"\nNeden: {neden}" : "");
    }

    // ================= Balonlar =================

    private void KarsilamaEkle() => BalonEkle(
        "Merhaba! Emir türleri, komisyon ve temel finans kavramlarını açıklayabilirim. " +
        "Alım-satım tavsiyesi vermem ve fiyat tahmini yapmam.",
        kullanicininMi: false, ustYazi: "Asistan", yaziRengi: Tema.Metin);

    private void MesajEkle(SohbetMesaji mesaj)
    {
        bool kullanici = mesaj.Rol == SohbetRolu.Kullanici;
        string ustYazi = kullanici
            ? $"Siz · {mesaj.Zaman:HH:mm}"
            : $"Asistan · {mesaj.Kaynak} · {mesaj.Zaman:HH:mm}";
        string metin = kullanici ? mesaj.Metin : SohbetMetni.Temizle(mesaj.Metin);
        BalonEkle(metin, kullanici, ustYazi, Tema.Metin);
    }

    private (LabelControl, SohbetBalonu) BalonEkle(string metin, bool kullanicininMi, string ustYazi, Color yaziRengi,
        Font? yazi = null, string? olcumMetni = null)
    {
        Color zemin = kullanicininMi ? _kullaniciZemini : _asistanZemini;
        // Metin balon zemininde okunmuyorsa (WCAG 4,5:1) beyaza çekilir.
        if (Tema.Kontrast(yaziRengi, zemin) < 4.5)
            yaziRengi = Color.White;

        var balon = new SohbetBalonu(metin, kullanicininMi, yazi ?? MesajYazisi, zemin, yaziRengi) { OlcumMetni = olcumMetni };
        var ust = new LabelControl { Text = ustYazi, AutoSizeMode = LabelAutoSizeMode.Horizontal };
        ust.Appearance.Font = KucukYazi;
        ust.Appearance.ForeColor = Tema.IkincilMetin;

        _mesajAlani.Controls.Add(ust);
        _mesajAlani.Controls.Add(balon);
        var oge = (ust, balon);
        _ogeler.Add(oge);
        Yerlestir();
        _mesajAlani.ScrollControlIntoView(balon);
        return oge;
    }

    /// <summary>Balonları alttan alta dizer: kullanıcınınkiler sağa, asistanınkiler sola yaslı.</summary>
    private void Yerlestir()
    {
        int genislik = _mesajAlani.ClientSize.Width - 2 * Kenar - SystemInformation.VerticalScrollBarWidth;
        if (genislik <= 50)
            return;
        int enGenis = (int)(genislik * BalonOrani);
        int kaydirma = _mesajAlani.AutoScrollPosition.Y;   // kaydırılmışken konumlar buna göre verilir

        _mesajAlani.SuspendLayout();
        int y = Kenar;
        foreach (var (ust, balon) in _ogeler)
        {
            balon.Size = balon.BoyutHesapla(enGenis);
            int x = balon.KullanicininMi ? Kenar + genislik - balon.Width : Kenar;
            int ustX = balon.KullanicininMi ? Kenar + genislik - ust.Width : Kenar + 2;

            ust.Location = new Point(ustX, y + kaydirma);
            y += ust.Height + 3;
            balon.Location = new Point(x, y + kaydirma);
            y += balon.Height + BalonArasi;
        }
        _mesajAlani.ResumeLayout();
    }

    private void SohbetiTemizle()
    {
        _asistan.Temizle();
        foreach (var (ust, balon) in _ogeler)
        {
            ust.Dispose();
            balon.Dispose();
        }
        _ogeler.Clear();
        _mesajAlani.Controls.Clear();
        KarsilamaEkle();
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
