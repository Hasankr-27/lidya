using DevExpress.Utils;
using DevExpress.XtraEditors;
using Lidya.Business.Servisler;
using Lidya.UI.Sunum;

namespace Lidya.UI;

/// <summary>
/// "Yeni simülasyon başlat" penceresi: simülasyonun adını ve başlangıç tutarını sorar.
/// Ad kutusunda önerilen ad ("Simülasyon N") hazır yazar, kullanıcı değiştirebilir.
/// Ad kuralları Business katmanındadır (HesapServisi.AdHatasi); hatalı girişte pencere kapanmaz,
/// altta kırmızı uyarı çıkar. Simülasyonu açarken HesapServisi.Olustur aynı kuralı yeniden uygular.
/// </summary>
public sealed class YeniSimulasyonDiyalogu : XtraForm
{
    private readonly TextEdit _txtAd;
    private readonly TextEdit _txtTutar;
    private readonly LabelControl _lblHata;
    private readonly IReadOnlyList<string> _mevcutAdlar;

    /// <summary>Kırpılmış simülasyon adı (yalnızca DialogResult.OK ise anlamlı).</summary>
    public string Ad { get; private set; } = string.Empty;

    /// <summary>Başlangıç tutarı (yalnızca DialogResult.OK ise anlamlı).</summary>
    public decimal Tutar { get; private set; }

    /// <param name="baslik">Pencere başlığı.</param>
    /// <param name="aciklama">Kullanıcıya ne istendiğini anlatan metin.</param>
    /// <param name="onerilenAd">Ad kutusunda hazır yazan öneri (HesapServisi.YeniAdOner).</param>
    /// <param name="mevcutAdlar">Kayıtlı simülasyonların adları; aynı ad pencere kapanmadan uyarılsın diye.</param>
    public YeniSimulasyonDiyalogu(string baslik, string aciklama, string onerilenAd, IReadOnlyList<string> mevcutAdlar)
    {
        _mevcutAdlar = mevcutAdlar;

        Text = baslik;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(380, 262);
        AutoScaleMode = AutoScaleMode.Font;

        var lblAciklama = new LabelControl
        {
            Text = aciklama,
            Location = new Point(16, 14),
            AutoSizeMode = LabelAutoSizeMode.None,
            Size = new Size(348, 40),
        };
        lblAciklama.Appearance.TextOptions.WordWrap = WordWrap.Wrap;

        var lblAd = new LabelControl { Text = "Simülasyon adı", Location = new Point(16, 60) };
        _txtAd = new TextEdit { Location = new Point(16, 78), Width = 348, Text = onerilenAd };
        _txtAd.Properties.Appearance.Font = new Font("Segoe UI", 12f);
        _txtAd.Properties.MaxLength = HesapServisi.AdEnUzun;
        _txtAd.TextChanged += (_, _) => _lblHata!.Text = "";

        var lblTutar = new LabelControl { Text = "Başlangıç tutarı (TRY)", Location = new Point(16, 116) };
        _txtTutar = new TextEdit { Location = new Point(16, 134), Width = 348 };
        _txtTutar.Properties.Appearance.Font = new Font("Segoe UI", 12f);
        _txtTutar.Properties.NullValuePrompt = "örn. 25.000 veya 1500,50";
        _txtTutar.TextChanged += (_, _) => _lblHata!.Text = "";

        _lblHata = new LabelControl
        {
            Location = new Point(16, 172),
            AutoSizeMode = LabelAutoSizeMode.None,
            Size = new Size(348, 36),
            Text = "",
        };
        _lblHata.Appearance.ForeColor = Tema.Zarar;
        _lblHata.Appearance.TextOptions.WordWrap = WordWrap.Wrap;

        var btnOnay = new SimpleButton { Text = "Başlat", Location = new Point(176, 216), Size = new Size(92, 30) };
        var btnIptal = new SimpleButton { Text = "Vazgeç", Location = new Point(272, 216), Size = new Size(92, 30), DialogResult = DialogResult.Cancel };
        btnOnay.Click += (_, _) => Onayla();

        Controls.AddRange(new Control[] { lblAciklama, lblAd, _txtAd, lblTutar, _txtTutar, _lblHata, btnOnay, btnIptal });
        CancelButton = btnIptal;

        // Enter ile onay, tuş BIRAKILINCA (diğer diyaloglardaki gibi; basılan Enter ana forma sızmasın).
        // Ad tuşa BASILDIĞI an okunur: DevExpress kutusu Enter'ı işlerken boşaltılmış metni eski değere
        // döndürüyor (AdDiyalogu'ndaki aynı durum); yoksa boş ad uyarısı yerine öneri sessizce kullanılırdı.
        KeyPreview = true;
        string? enterdakiAd = null;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;
            e.SuppressKeyPress = true;
            enterdakiAd = _txtAd.Text;
        };
        KeyUp += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !btnIptal.Focused && enterdakiAd is { } ad)
            {
                e.Handled = true;
                enterdakiAd = null;
                Onayla(ad);
            }
        };
        Shown += (_, _) => { _txtAd.Focus(); _txtAd.SelectAll(); };
    }

    private void Onayla(string? adMetni = null)
    {
        adMetni ??= _txtAd.Text;

        if (HesapServisi.AdHatasi(adMetni, _mevcutAdlar) is { } adHatasi)
        {
            if (_txtAd.Text != adMetni)
                _txtAd.Text = adMetni;   // kutu, reddedilen metni göstersin
            _lblHata.Text = adHatasi;
            _txtAd.Focus();
            return;
        }

        string metin = GirdiOkuyucu.BinlikAyraclariniTemizle(_txtTutar.Text);
        if (!GirdiOkuyucu.PozitifTutarOku(metin, "Başlangıç tutarı", out var tutar, out var tutarHatasi))
        {
            _lblHata.Text = tutarHatasi;
            _txtTutar.Focus();
            return;
        }

        Ad = adMetni.Trim();
        Tutar = tutar;
        DialogResult = DialogResult.OK;
        Close();
    }
}
