using DevExpress.Utils;
using DevExpress.XtraEditors;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.UI;

/// <summary>
/// Simülasyonu yeniden adlandırma penceresi. Kaydetme işini çağıran taraf verir (Business katmanına gider);
/// kural hatasında (boş ad, aynı ad) pencere kapanmaz, mesaj altta kırmızı yazılır.
/// </summary>
public sealed class AdDiyalogu : XtraForm
{
    private readonly TextEdit _txtAd;
    private readonly LabelControl _lblHata;
    private readonly SimpleButton _btnKaydet;
    private readonly Func<string, Task> _kaydetAsync;

    public AdDiyalogu(string mevcutAd, Func<string, Task> kaydetAsync)
    {
        _kaydetAsync = kaydetAsync;

        Text = "Yeniden adlandır";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(380, 170);
        AutoScaleMode = AutoScaleMode.Font;

        var lblAciklama = new LabelControl { Text = $"'{mevcutAd}' için yeni ad:", Location = new Point(16, 16) };

        _txtAd = new TextEdit { Location = new Point(16, 40), Width = 348, Text = mevcutAd };
        _txtAd.Properties.Appearance.Font = new Font("Segoe UI", 12f);
        _txtAd.Properties.MaxLength = Business.Servisler.HesapServisi.AdEnUzun;
        _txtAd.TextChanged += (_, _) => _lblHata!.Text = "";

        _lblHata = new LabelControl
        {
            Location = new Point(16, 76),
            AutoSizeMode = LabelAutoSizeMode.None,
            Size = new Size(348, 36),
            Text = "",
        };
        _lblHata.Appearance.ForeColor = Sunum.Tema.Zarar;
        _lblHata.Appearance.TextOptions.WordWrap = WordWrap.Wrap;

        _btnKaydet = new SimpleButton { Text = "Kaydet", Location = new Point(176, 124), Size = new Size(92, 30) };
        var btnIptal = new SimpleButton { Text = "Vazgeç", Location = new Point(272, 124), Size = new Size(92, 30), DialogResult = DialogResult.Cancel };
        _btnKaydet.Click += async (_, _) => await KaydetAsync();

        Controls.AddRange(new Control[] { lblAciklama, _txtAd, _lblHata, _btnKaydet, btnIptal });
        CancelButton = btnIptal;

        // Enter ile kaydet (TutarDiyalogu'ndaki gibi tuş bırakılınca; basılan Enter ana forma sızmasın).
        // Metin tuşa BASILDIĞI an okunur: DevExpress kutusu Enter'ı işlerken boş metni eski değere geri
        // döndürüyor; KeyUp'ta okunsaydı boş ad uyarısı yerine eski ad sessizce "kaydedilirdi".
        KeyPreview = true;
        string? enterdakiMetin = null;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;
            e.SuppressKeyPress = true;
            enterdakiMetin = _txtAd.Text;
        };
        KeyUp += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !btnIptal.Focused && enterdakiMetin is { } metin)
            {
                e.Handled = true;
                enterdakiMetin = null;
                await KaydetAsync(metin);
            }
        };
        Shown += (_, _) => { _txtAd.Focus(); _txtAd.SelectAll(); };
    }

    private async Task KaydetAsync(string? metin = null)
    {
        if (!_btnKaydet.Enabled)
            return;   // kayıt sürüyor

        metin ??= _txtAd.Text;
        _btnKaydet.Enabled = false;
        try
        {
            await _kaydetAsync(metin);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (PortfoySimException ex)
        {
            // Boş ad, aynı ad vb.: Business katmanının Türkçe mesajı. Kutu, reddedilen metni göstersin.
            if (_txtAd.Text != metin)
                _txtAd.Text = metin;
            _lblHata.Text = ex.Message;
            _txtAd.Focus();
        }
        finally
        {
            if (!IsDisposed)
                _btnKaydet.Enabled = true;
        }
    }
}
