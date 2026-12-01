using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.UI.Sunum;

namespace PortfolioSim.UI;

/// <summary>
/// "Simülasyonlar" penceresi: kayıtlı tüm simülasyonları tablo halinde gösterir (ad, oluşturma tarihi, para birimi,
/// nakit, toplam portföy değeri, işlem sayısı). Yeniden adlandırma ve silme burada yapılır ve tablo tazelenir;
/// "Aç" ve "Yeni simülasyon" pencereyi kapatır, asıl işi ana form yapar (AcilacakHesapId / YeniSimulasyonIstendi).
/// Veritabanına doğrudan erişmez: her şey ISimulasyonIslemleri üzerinden ana forma (oradan Business'a) gider.
/// </summary>
public sealed class SimulasyonlarDiyalogu : XtraForm
{
    private readonly ISimulasyonIslemleri _islemler;
    private readonly GridControl _grid;
    private readonly GridView _gorunum;
    private readonly SimpleButton _btnAc;
    private readonly SimpleButton _btnAdDegistir;
    private readonly SimpleButton _btnSil;
    private readonly SimpleButton _btnYeni;
    private readonly LabelControl _lblMesaj;
    private static readonly Font KalinYazi = new("Segoe UI", 11f, FontStyle.Bold);

    /// <summary>"Aç" ile kapandıysa açılacak simülasyon.</summary>
    public int? AcilacakHesapId { get; private set; }

    /// <summary>"Yeni simülasyon" ile kapandıysa true; ana form başlangıç tutarını sorar.</summary>
    public bool YeniSimulasyonIstendi { get; private set; }

    public SimulasyonlarDiyalogu(ISimulasyonIslemleri islemler)
    {
        _islemler = islemler;

        Text = "Simülasyonlar";
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        ClientSize = new Size(1180, 460);   // yedi kolon yatay kaydırmasız sığsın
        MinimumSize = new Size(820, 360);
        AutoScaleMode = AutoScaleMode.Font;

        // ---- Tablo ----
        var panelGrid = new PanelControl { Dock = DockStyle.Fill };
        (_grid, _gorunum) = AnaForm.GridOlustur(panelGrid, "Kayıtlı simülasyon yok.");
        AnaForm.KolonEkle(_gorunum, nameof(SimulasyonSatiri.Durum), "Durum", 80, sagaYasla: false);
        AnaForm.KolonEkle(_gorunum, nameof(SimulasyonSatiri.Ad), "Ad", 200);
        AnaForm.KolonEkle(_gorunum, nameof(SimulasyonSatiri.OlusturmaTarihi), "Oluşturma tarihi", 140,
            siralamaAlani: nameof(SimulasyonSatiri.OlusturmaZamani), sagaYasla: false);
        AnaForm.KolonEkle(_gorunum, nameof(SimulasyonSatiri.ParaBirimi), "Para birimi", 90);
        AnaForm.KolonEkle(_gorunum, nameof(SimulasyonSatiri.Nakit), "Nakit bakiye", 140, siralamaAlani: nameof(SimulasyonSatiri.NakitSayi));
        AnaForm.KolonEkle(_gorunum, nameof(SimulasyonSatiri.PortfoyDegeri), "Toplam portföy değeri", 170,
            siralamaAlani: nameof(SimulasyonSatiri.PortfoyDegeriSayi));
        AnaForm.KolonEkle(_gorunum, nameof(SimulasyonSatiri.IslemSayisi), "İşlem sayısı", 100, sagaYasla: true);

        // Açık simülasyonun satırı kalın; çift tıklayınca açılır.
        _gorunum.RowStyle += (_, e) =>
        {
            if (e.RowHandle >= 0 && _gorunum.GetRow(e.RowHandle) is SimulasyonSatiri { Durum.Length: > 0 })
                e.Appearance.Font = KalinYazi;
        };
        _gorunum.DoubleClick += (_, _) =>
        {
            var tik = _gorunum.CalcHitInfo(_grid.PointToClient(MousePosition));
            if (tik.InRow && tik.RowHandle >= 0)
                Ac();
        };
        _gorunum.FocusedRowChanged += (_, _) => DugmeleriAyarla(etkin: true);

        // ---- Alt şerit: düğmeler + mesaj ----
        var alt = new PanelControl { Dock = DockStyle.Bottom, Height = 92 };
        _lblMesaj = new LabelControl
        {
            Dock = DockStyle.Top,
            Height = 30,
            AutoSizeMode = LabelAutoSizeMode.None,
            Padding = new Padding(10, 6, 10, 0),
            Text = "",
        };

        var dugmeler = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8, 6, 8, 0), WrapContents = false };
        SimpleButton Dugme(string metin, int genislik, bool kalin = false)
        {
            var d = new SimpleButton { Text = metin, Width = genislik, Height = 34, Margin = new Padding(0, 0, 8, 0) };
            d.Appearance.Font = new Font("Segoe UI", 10f, kalin ? FontStyle.Bold : FontStyle.Regular);
            dugmeler.Controls.Add(d);
            return d;
        }
        _btnAc = Dugme("Aç", 110, kalin: true);
        _btnAdDegistir = Dugme("Yeniden adlandır…", 160);
        _btnSil = Dugme("Sil…", 100);
        _btnYeni = Dugme("Yeni simülasyon…", 160);
        var btnKapat = Dugme("Kapat", 100);
        btnKapat.DialogResult = DialogResult.Cancel;
        CancelButton = btnKapat;

        _btnAc.Click += (_, _) => Ac();
        _btnAdDegistir.Click += async (_, _) => await AdDegistirAsync();
        _btnSil.Click += async (_, _) => await SilAsync();
        _btnYeni.Click += (_, _) =>
        {
            YeniSimulasyonIstendi = true;
            DialogResult = DialogResult.OK;
            Close();
        };

        alt.Controls.Add(dugmeler);
        alt.Controls.Add(_lblMesaj);

        Controls.Add(panelGrid);
        Controls.Add(alt);

        Shown += async (_, _) => await YukleAsync();
    }

    private SimulasyonSatiri? SeciliSatir => _gorunum.GetFocusedRow() as SimulasyonSatiri;

    /// <summary>Özetleri ana formdan (Business) alıp tabloya basar; seçili satır mümkünse korunur.</summary>
    private async Task YukleAsync(int? secilecekId = null)
    {
        DugmeleriAyarla(etkin: false);
        try
        {
            secilecekId ??= SeciliSatir?.Id ?? _islemler.AcikHesapId;
            var ozetler = await _islemler.OzetleriGetirAsync();
            if (IsDisposed)
                return;

            int acikId = _islemler.AcikHesapId;
            var satirlar = ozetler.Select(o => SimulasyonSatiri.Olustur(o, acik: o.Id == acikId)).ToList();
            _grid.DataSource = satirlar;

            int sira = satirlar.FindIndex(s => s.Id == secilecekId);
            if (sira >= 0)
                _gorunum.FocusedRowHandle = _gorunum.GetRowHandle(sira);
        }
        catch (Exception ex)
        {
            MesajYaz(Hata(ex), hata: true);
        }
        finally
        {
            if (!IsDisposed)
                DugmeleriAyarla(etkin: true);
        }
    }

    private void Ac()
    {
        if (SeciliSatir is not { } satir)
            return;
        AcilacakHesapId = satir.Id;
        DialogResult = DialogResult.OK;
        Close();
    }

    private async Task AdDegistirAsync()
    {
        if (SeciliSatir is not { } satir)
            return;

        using var diyalog = new AdDiyalogu(satir.Ad, yeniAd => _islemler.AdDegistirAsync(satir.Id, yeniAd));
        if (diyalog.ShowDialog(this) != DialogResult.OK)
            return;

        await YukleAsync(satir.Id);
        MesajYaz("Simülasyonun adı değiştirildi.", hata: false);
    }

    private async Task SilAsync()
    {
        if (SeciliSatir is not { } satir)
            return;

        DugmeleriAyarla(etkin: false);
        try
        {
            // Silinemeyecekse (son kalan simülasyon) hiç sormadan nedenini söyle.
            if (await _islemler.SilmeEngeliAsync(satir.Id) is { } engel)
            {
                MesajYaz(engel, hata: true);
                return;
            }

            var cevap = XtraMessageBox.Show(this,
                $"\"{satir.Ad}\" simülasyonu ve tüm emirleri, işlemleri, pozisyonları silinecek. Emin misiniz?\n\n" +
                "Bu işlem geri alınamaz. (Varlıkların fiyat geçmişi silinmez.)",
                "Simülasyonu sil", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (cevap != DialogResult.Yes)
                return;

            bool acikOlanSilindi = satir.Id == _islemler.AcikHesapId;
            await _islemler.SilAsync(satir.Id);
            await YukleAsync(_islemler.AcikHesapId);
            MesajYaz(acikOlanSilindi
                ? $"\"{satir.Ad}\" silindi. Ana ekran başka bir simülasyona geçti."
                : $"\"{satir.Ad}\" silindi.", hata: false);
        }
        catch (Exception ex)
        {
            MesajYaz(Hata(ex), hata: true);
        }
        finally
        {
            if (!IsDisposed)
                DugmeleriAyarla(etkin: true);
        }
    }

    private void DugmeleriAyarla(bool etkin)
    {
        bool secili = etkin && SeciliSatir is not null;
        _btnAc.Enabled = secili;
        _btnAdDegistir.Enabled = secili;
        _btnSil.Enabled = secili;
        _btnYeni.Enabled = etkin;
    }

    private void MesajYaz(string mesaj, bool hata)
    {
        _lblMesaj.Appearance.ForeColor = hata ? Tema.Zarar : Tema.Kar;
        _lblMesaj.Text = mesaj;
    }

    /// <summary>Kendi hatalarımız zaten Türkçe ve açıklayıcı; beklenmeyenler genel mesajla.</summary>
    private static string Hata(Exception ex) =>
        ex is PortfoySimException ? ex.Message : $"Beklenmeyen bir hata oluştu: {ex.Message}";
}
