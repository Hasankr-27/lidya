using DevExpress.Utils;
using DevExpress.XtraEditors;
using PortfolioSim.UI.Sunum;

namespace PortfolioSim.UI;

/// <summary>
/// Tutar soran küçük modal pencere (para yatır, para çek, başlangıç bakiyesi).
/// Girdi biçimini kendisi doğrular; hatalı girişte pencere kapanmaz, altta kırmızı uyarı çıkar.
/// İş kurallarını (örn. bakiye yeterli mi) bilmez, onları çağıran taraf Business katmanından alır.
/// </summary>
public sealed class TutarDiyalogu : XtraForm
{
    private readonly TextEdit _txtTutar;
    private readonly LabelControl _lblHata;
    private readonly string _alanAdi;

    /// <summary>Kullanıcının girdiği geçerli tutar (yalnızca DialogResult.OK ise anlamlı).</summary>
    public decimal Tutar { get; private set; }

    /// <param name="baslik">Pencere başlığı (örn. "Para yatır").</param>
    /// <param name="aciklama">Kullanıcıya ne istendiğini anlatan metin.</param>
    /// <param name="alanAdi">Hata mesajlarında geçen ad (örn. "Yatırılacak tutar").</param>
    /// <param name="onerilen">Kutuda hazır yazan değer; null ise boş.</param>
    /// <param name="onayMetni">Onay düğmesinin yazısı.</param>
    public TutarDiyalogu(string baslik, string aciklama, string alanAdi, decimal? onerilen = null, string onayMetni = "Tamam")
    {
        _alanAdi = alanAdi;

        Text = baslik;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(380, 190);
        AutoScaleMode = AutoScaleMode.Font;

        var lblAciklama = new LabelControl
        {
            Text = aciklama,
            Location = new Point(16, 14),
            AutoSizeMode = LabelAutoSizeMode.None,
            Size = new Size(348, 40),
        };
        lblAciklama.Appearance.TextOptions.WordWrap = WordWrap.Wrap;

        _txtTutar = new TextEdit { Location = new Point(16, 60), Width = 348 };
        _txtTutar.Properties.Appearance.Font = new Font("Segoe UI", 12f);
        _txtTutar.Properties.NullValuePrompt = "örn. 25.000 veya 1500,50";
        if (onerilen is { } o)
            _txtTutar.Text = SatirDonusturucu.Sayi(o);
        _txtTutar.TextChanged += (_, _) => _lblHata!.Text = "";

        _lblHata = new LabelControl
        {
            Location = new Point(16, 96),
            AutoSizeMode = LabelAutoSizeMode.None,
            Size = new Size(348, 36),
            Text = "",
        };
        _lblHata.Appearance.ForeColor = Sunum.Tema.Zarar;
        _lblHata.Appearance.TextOptions.WordWrap = WordWrap.Wrap;

        var btnOnay = new SimpleButton { Text = onayMetni, Location = new Point(176, 144), Size = new Size(92, 30) };
        var btnIptal = new SimpleButton { Text = "Vazgeç", Location = new Point(272, 144), Size = new Size(92, 30), DialogResult = DialogResult.Cancel };
        btnOnay.Click += (_, _) => Onayla();

        Controls.AddRange(new Control[] { lblAciklama, _txtTutar, _lblHata, btnOnay, btnIptal });
        CancelButton = btnIptal;

        // Enter ile onay: tuş BIRAKILINCA (KeyUp) onaylanır. AcceptButton tuşa basılınca kapatırdı; o zaman
        // bırakılan Enter ana formdaki odaklı düğmeye (örn. "Yeni simülasyon") gider ve diyaloğu yeniden açardı.
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) e.SuppressKeyPress = true; };
        KeyUp += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !btnIptal.Focused)
            {
                e.Handled = true;
                Onayla();
            }
        };
        Shown += (_, _) => { _txtTutar.Focus(); _txtTutar.SelectAll(); };
    }

    private void Onayla()
    {
        string metin = GirdiOkuyucu.BinlikAyraclariniTemizle(_txtTutar.Text);
        if (!GirdiOkuyucu.PozitifTutarOku(metin, _alanAdi, out var tutar, out var hata))
        {
            _lblHata.Text = hata;
            _txtTutar.Focus();
            return;
        }

        Tutar = tutar;
        DialogResult = DialogResult.OK;
        Close();
    }
}
