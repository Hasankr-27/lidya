#nullable enable
﻿using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraCharts;
using DevExpress.XtraTab;
using PortfolioSim.Domain.Enums;
using PortfolioSim.UI.Sunum;

namespace PortfolioSim.UI
{
    /// <summary>
    /// Formun görünümü: kontroller burada kodla oluşturulur ve yerleştirilir (Visual Studio designer'ı kullanılmıyor).
    /// Davranış (veri yükleme, emir verme, fiyat akışı) AnaForm.cs'tedir.
    /// </summary>
    partial class AnaForm
    {
        private System.ComponentModel.IContainer components = null!;

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                components?.Dispose();
                KaynaklariBirak();
            }
            base.Dispose(disposing);
        }

        // ---- Üst panel: özet ----
        private PanelControl panelUst = null!;
        private LabelControl lblPortfoyDegeri = null!;
        private LabelControl lblNakit = null!;
        private LabelControl lblKarZarar = null!;
        private LabelControl lblBekleyenEmir = null!;
        private SimpleButton btnParaYatir = null!;
        private SimpleButton btnParaCek = null!;

        // ---- Sağ panel: emir formu ----
        private PanelControl panelSag = null!;
        private LookUpEdit lueVarlik = null!;
        private LabelControl lblSeciliFiyat = null!;
        private RadioGroup rgYon = null!;
        private ComboBoxEdit cmbEmirTuru = null!;
        private RadioGroup rgMiktarTuru = null!;
        private LabelControl lblMiktar = null!;
        private TextEdit txtAdet = null!;
        private LabelControl lblOnizleme = null!;
        private TextEdit txtFiyat = null!;
        private SimpleButton btnEmirVer = null!;
        private LabelControl lblHata = null!;
        private SimpleButton btnAkis = null!;
        private SimpleButton btnYeniSimulasyon = null!;

        // ---- Alt panel: uyarı ve kaynak ----
        private PanelControl panelAlt = null!;
        private LabelControl lblUyari = null!;
        private LabelControl lblKaynak = null!;

        // ---- Orta: sekmeler ve grid'ler ----
        private XtraTabControl tabAna = null!;
        private XtraTabPage tabPortfoy = null!;
        private XtraTabPage tabEmirler = null!;
        private XtraTabPage tabVarliklar = null!;
        private GridControl gridPortfoy = null!;
        private GridView gvPortfoy = null!;
        private GridControl gridEmirler = null!;
        private GridView gvEmirler = null!;
        private GridControl gridVarliklar = null!;
        private GridView gvVarliklar = null!;

        // ---- Yatırımlarım sekmesi (gerçekleşmiş işlemler, salt okunur) ----
        private XtraTabPage tabYatirimlar = null!;
        private GridControl gridYatirimlar = null!;
        private GridView gvYatirimlar = null!;
        private LabelControl lblToplamAlis = null!;
        private LabelControl lblToplamSatis = null!;
        private LabelControl lblToplamKomisyon = null!;
        private LabelControl lblIslemSayisi = null!;

        // ---- Grafik sekmesi ----
        private XtraTabPage tabGrafik = null!;
        private LookUpEdit lueGrafikVarlik = null!;
        private CheckEdit chkSadecePortfoy = null!;
        private ChartControl chartFiyat = null!;
        private ChartControl chartPortfoy = null!;
        private ChartTitle ttlSonFiyat = null!;
        private ChartTitle ttlKaynak = null!;
        private RadioGroup rgGrafikAraligi = null!;
        private LabelControl lblGrafikBilgi = null!;

        private System.Windows.Forms.Timer tmrAkis = null!;
        private System.Windows.Forms.Timer tmrVurgu = null!;

        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            SuspendLayout();

            Text = "PortfolioSim — Portföy ve Emir Simülatörü";
            ClientSize = new Size(1240, 800);
            MinimumSize = new Size(1050, 720);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;

            UstPaneliOlustur();
            SagPaneliOlustur();
            AltPaneliOlustur();
            SekmeleriOlustur();

            tmrAkis = new System.Windows.Forms.Timer(components) { Interval = 3000 };
            tmrVurgu = new System.Windows.Forms.Timer(components) { Interval = 50 };   // satır vurgusunun sönmesi için yeniden çizim

            // Dock sırası: WinForms son eklenen kontrolü ÖNCE yerleştirir.
            // Üst ve alt panel tam genişlik alsın, sağ panel ortada kalan yüksekliği, sekmeler geri kalanı.
            Controls.Add(tabAna);
            Controls.Add(panelSag);
            Controls.Add(panelAlt);
            Controls.Add(panelUst);

            ResumeLayout(false);
        }

        // ================= Üst panel =================

        private void UstPaneliOlustur()
        {
            panelUst = new PanelControl { Dock = DockStyle.Top, Height = 104 };

            var tablo = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, Padding = new Padding(8, 4, 8, 4) };
            // Tutar kutuları geniş, "Bekleyen emir" (tek sayı) dar.
            foreach (float yuzde in new[] { 30f, 30f, 28f, 12f })
                tablo.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, yuzde));
            tablo.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150f));   // para yatır / çek düğmeleri
            tablo.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            tablo.Controls.Add(OzetKutusu("Portföy değeri", out lblPortfoyDegeri), 0, 0);
            tablo.Controls.Add(OzetKutusu("Nakit bakiye", out lblNakit), 1, 0);
            tablo.Controls.Add(OzetKutusu("Toplam kâr/zarar", out lblKarZarar), 2, 0);
            tablo.Controls.Add(OzetKutusu("Bekleyen emir", out lblBekleyenEmir), 3, 0);
            tablo.Controls.Add(ParaDugmeleri(), 4, 0);

            panelUst.Controls.Add(tablo);
        }

        /// <summary>Üst panelin sağındaki "Para yatır" ve "Para çek" düğmeleri (alt alta).</summary>
        private Panel ParaDugmeleri()
        {
            var kutu = new Panel { Dock = DockStyle.Fill, Margin = new Padding(4) };
            btnParaYatir = new SimpleButton { Text = "Para yatır", Dock = DockStyle.Top, Height = 32 };
            btnParaCek = new SimpleButton { Text = "Para çek", Dock = DockStyle.Bottom, Height = 32 };
            btnParaYatir.Appearance.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnParaCek.Appearance.Font = new Font("Segoe UI", 9.5f);
            kutu.Controls.Add(btnParaCek);
            kutu.Controls.Add(btnParaYatir);
            return kutu;
        }

        /// <summary>Başlık (küçük, gri) + değer (büyük, kalın) içeren bir özet kutusu.</summary>
        private static Panel OzetKutusu(string baslik, out LabelControl degerEtiketi)
        {
            var kutu = new Panel { Dock = DockStyle.Fill, Margin = new Padding(4) };

            degerEtiketi = new LabelControl
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Text = "—",
            };
            degerEtiketi.Appearance.Font = new Font("Segoe UI", 20f, FontStyle.Bold);   // büyük rakamlar (en az 20pt)
            degerEtiketi.Appearance.TextOptions.VAlignment = VertAlignment.Top;

            var baslikEtiketi = new LabelControl
            {
                Dock = DockStyle.Top,
                AutoSizeMode = LabelAutoSizeMode.None,
                Height = 20,
                Text = baslik,
            };
            baslikEtiketi.Appearance.Font = new Font("Segoe UI", 9f);   // etiket küçük ve gri
            baslikEtiketi.Appearance.ForeColor = Tema.IkincilMetin;

            // Fill önce eklenir ki Top başlık üstte yerini alsın.
            kutu.Controls.Add(degerEtiketi);
            kutu.Controls.Add(baslikEtiketi);
            return kutu;
        }

        // ================= Sağ panel: emir formu =================

        private void SagPaneliOlustur()
        {
            panelSag = new PanelControl { Dock = DockStyle.Right, Width = 270, Padding = new Padding(12) };

            const int sol = 14;
            const int genislik = 240;
            int y = 12;

            var baslik = new LabelControl { Text = "Emir ver", Location = new Point(sol, y) };
            baslik.Appearance.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            panelSag.Controls.Add(baslik);
            y += 34;

            // Varlık seçimi
            panelSag.Controls.Add(new LabelControl { Text = "Varlık", Location = new Point(sol, y) });
            y += 20;
            lueVarlik = new LookUpEdit { Location = new Point(sol, y), Width = genislik };
            lueVarlik.Properties.DisplayMember = "Gorunen";
            lueVarlik.Properties.ValueMember = "Sembol";
            lueVarlik.Properties.NullText = "Varlık seçin";
            lueVarlik.Properties.DropDownRows = 15;
            lueVarlik.Properties.PopupWidth = 360;
            lueVarlik.Properties.Columns.Add(new LookUpColumnInfo("Sembol", "Sembol", 60));
            lueVarlik.Properties.Columns.Add(new LookUpColumnInfo("Ad", "Ad", 170));
            lueVarlik.Properties.Columns.Add(new LookUpColumnInfo("GuncelFiyat", "Fiyat", 100));
            panelSag.Controls.Add(lueVarlik);
            y += 24;
            lblSeciliFiyat = new LabelControl { Location = new Point(sol, y), Text = " " };
            lblSeciliFiyat.Appearance.ForeColor = Tema.IkincilMetin;
            panelSag.Controls.Add(lblSeciliFiyat);
            y += 24;

            // Yön
            panelSag.Controls.Add(new LabelControl { Text = "Yön", Location = new Point(sol, y) });
            y += 20;
            rgYon = new RadioGroup { Location = new Point(sol, y), Size = new Size(genislik, 28) };
            rgYon.Properties.Columns = 2;
            rgYon.Properties.Items.Add(new RadioGroupItem(EmirYonu.Al, "Al"));
            rgYon.Properties.Items.Add(new RadioGroupItem(EmirYonu.Sat, "Sat"));
            rgYon.SelectedIndex = 0;
            panelSag.Controls.Add(rgYon);
            y += 34;

            // Emir türü
            panelSag.Controls.Add(new LabelControl { Text = "Emir türü", Location = new Point(sol, y) });
            y += 20;
            cmbEmirTuru = new ComboBoxEdit { Location = new Point(sol, y), Width = genislik };
            cmbEmirTuru.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;   // sadece listeden seçilir
            cmbEmirTuru.Properties.Items.AddRange(new[] { EmirTuruPiyasa, EmirTuruLimit, EmirTuruStop });
            cmbEmirTuru.SelectedIndex = 0;
            panelSag.Controls.Add(cmbEmirTuru);
            y += 32;

            // Miktar: adet mi, tutar mı?
            rgMiktarTuru = new RadioGroup { Location = new Point(sol, y), Size = new Size(genislik, 28) };
            rgMiktarTuru.Properties.Columns = 2;
            rgMiktarTuru.Properties.Items.Add(new RadioGroupItem(MiktarAdet, "Adet ile"));
            rgMiktarTuru.Properties.Items.Add(new RadioGroupItem(MiktarTutar, "Tutar ile"));
            rgMiktarTuru.SelectedIndex = 0;
            panelSag.Controls.Add(rgMiktarTuru);
            y += 32;

            lblMiktar = new LabelControl { Text = "Adet", Location = new Point(sol, y) };
            panelSag.Controls.Add(lblMiktar);
            y += 20;
            txtAdet = new TextEdit { Location = new Point(sol, y), Width = genislik };
            txtAdet.Properties.NullValuePrompt = "örn. 10";
            panelSag.Controls.Add(txtAdet);
            y += 32;

            // Fiyat (limit / stop)
            panelSag.Controls.Add(new LabelControl { Text = "Fiyat (limit / stop, varlığın para biriminde)", Location = new Point(sol, y) });
            y += 20;
            txtFiyat = new TextEdit { Location = new Point(sol, y), Width = genislik };
            txtFiyat.Properties.NullValuePrompt = "Piyasa emrinde gerekmez";
            panelSag.Controls.Add(txtFiyat);
            y += 32;

            // Önizleme: kaç adet, tahmini maliyet (komisyon dahil), işlem sonrası nakit.
            lblOnizleme = new LabelControl
            {
                Location = new Point(sol, y),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(genislik, 86),
                Text = "",
            };
            lblOnizleme.Appearance.TextOptions.WordWrap = WordWrap.Wrap;
            lblOnizleme.Appearance.TextOptions.VAlignment = VertAlignment.Top;
            lblOnizleme.Padding = new Padding(4);
            panelSag.Controls.Add(lblOnizleme);
            y += 92;

            btnEmirVer = new SimpleButton { Text = "Emir ver", Location = new Point(sol, y), Size = new Size(genislik, 34) };
            btnEmirVer.Appearance.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            panelSag.Controls.Add(btnEmirVer);
            y += 42;

            // Hata / bilgi mesajı: birkaç satıra sarılır.
            lblHata = new LabelControl
            {
                Location = new Point(sol, y),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(genislik, 58),
                Text = "",
            };
            lblHata.Appearance.TextOptions.WordWrap = WordWrap.Wrap;
            lblHata.Appearance.TextOptions.VAlignment = VertAlignment.Top;
            lblHata.Appearance.ForeColor = Tema.Zarar;
            panelSag.Controls.Add(lblHata);
            y += 62;

            btnAkis = new SimpleButton { Text = "Fiyat akışını başlat", Location = new Point(sol, y), Size = new Size(genislik, 34) };
            panelSag.Controls.Add(btnAkis);
            y += 52;

            // Yeni simülasyon: kullanıcı istediği tutarla (20 bin, 500 bin...) baştan başlar; eski simülasyon kayıtlı kalır.
            btnYeniSimulasyon = new SimpleButton { Text = "Yeni simülasyon başlat…", Location = new Point(sol, y), Size = new Size(genislik, 34) };
            btnYeniSimulasyon.ToolTip = "Başlangıç tutarını siz belirlersiniz; mevcut simülasyon silinmez.";
            panelSag.Controls.Add(btnYeniSimulasyon);
        }

        // ================= Alt panel =================

        private void AltPaneliOlustur()
        {
            panelAlt = new PanelControl { Dock = DockStyle.Bottom, Height = 28, Padding = new Padding(8, 0, 8, 0) };

            lblUyari = new LabelControl
            {
                Dock = DockStyle.Left,
                Text = "Eğitim amaçlı simülasyondur. Gerçek alım satım yapılmaz, yatırım tavsiyesi değildir.",
            };
            lblUyari.Appearance.ForeColor = Tema.Uyari;   // koyu zeminde en az 7:1 kontrast
            lblUyari.Appearance.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblUyari.Appearance.TextOptions.VAlignment = VertAlignment.Center;
            lblUyari.AutoSizeMode = LabelAutoSizeMode.Horizontal;

            // Kaynak bilgisi kalan alanı doldurur; sığmazsa "…" ile kısalır (tamamı tooltip'te). Uyarı hep tam görünür.
            lblKaynak = new LabelControl { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, Text = "Fiyat kaynağı: —" };
            lblKaynak.Appearance.ForeColor = Tema.IkincilMetin;
            lblKaynak.Appearance.TextOptions.VAlignment = VertAlignment.Center;
            lblKaynak.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
            lblKaynak.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;

            panelAlt.Controls.Add(lblKaynak);
            panelAlt.Controls.Add(lblUyari);
        }

        // ================= Orta: sekmeler =================

        private void SekmeleriOlustur()
        {
            tabAna = new XtraTabControl { Dock = DockStyle.Fill };
            tabPortfoy = new XtraTabPage { Text = "Portföy" };
            tabEmirler = new XtraTabPage { Text = "Emirler" };
            tabVarliklar = new XtraTabPage { Text = "Varlıklar" };
            tabYatirimlar = new XtraTabPage { Text = "Yatırımlarım" };
            tabGrafik = new XtraTabPage { Text = "Grafik" };
            tabAna.TabPages.AddRange(new[] { tabPortfoy, tabEmirler, tabYatirimlar, tabVarliklar, tabGrafik });

            // Portföy
            (gridPortfoy, gvPortfoy) = GridOlustur(tabPortfoy);
            KolonEkle(gvPortfoy, "Sembol", "Sembol", 95);
            KolonEkle(gvPortfoy, "Adet", "Adet", 80, siralamaAlani: "AdetSayi");
            KolonEkle(gvPortfoy, "GuncelFiyat", "Güncel fiyat", 110, siralamaAlani: "GuncelFiyatSayi");
            KolonEkle(gvPortfoy, "OrtalamaMaliyet", "Ort. maliyet", 110, siralamaAlani: "OrtalamaMaliyetSayi");
            KolonEkle(gvPortfoy, "Maliyet", "Toplam maliyet", 130, siralamaAlani: "MaliyetSayi");
            KolonEkle(gvPortfoy, "GuncelDeger", "Güncel değer", 130, siralamaAlani: "GuncelDegerSayi");
            KolonEkle(gvPortfoy, "KarZarar", "Kâr/Zarar", 120, siralamaAlani: "KarZararSayi");
            KolonEkle(gvPortfoy, "KarZararYuzdesi", "K/Z %", 95, siralamaAlani: "KarZararYuzdesiSayi");

            // Emirler
            (gridEmirler, gvEmirler) = GridOlustur(tabEmirler);
            KolonEkle(gvEmirler, "No", "No", 50, sagaYasla: true);
            KolonEkle(gvEmirler, "Tarih", "Tarih", 140, siralamaAlani: "Zaman", sagaYasla: false);
            KolonEkle(gvEmirler, "Sembol", "Sembol", 95);
            KolonEkle(gvEmirler, "Yon", "Yön", 50);
            KolonEkle(gvEmirler, "Tur", "Tür", 60);
            KolonEkle(gvEmirler, "Adet", "Adet", 70, siralamaAlani: "AdetSayi");
            KolonEkle(gvEmirler, "EmirFiyati", "Emir fiyatı", 100, siralamaAlani: "EmirFiyatiSayi");
            KolonEkle(gvEmirler, "Durum", "Durum", 90);
            KolonEkle(gvEmirler, "GerceklesenFiyat", "Gerçekleşen fiyat", 120, siralamaAlani: "GerceklesenFiyatSayi");
            KolonEkle(gvEmirler, "NetTutar", "Net tutar", 120, siralamaAlani: "NetTutarSayi");

            // Varlıklar
            (gridVarliklar, gvVarliklar) = GridOlustur(tabVarliklar);
            KolonEkle(gvVarliklar, "Sembol", "Sembol", 95);
            KolonEkle(gvVarliklar, "Ad", "Ad", 170);
            KolonEkle(gvVarliklar, "Piyasa", "Piyasa", 60);
            KolonEkle(gvVarliklar, "Tur", "Tür", 60);
            KolonEkle(gvVarliklar, "ParaBirimi", "Birim", 70);
            KolonEkle(gvVarliklar, "GuncelFiyat", "Güncel fiyat", 120, siralamaAlani: "GuncelFiyatSayi");
            KolonEkle(gvVarliklar, "Degisim", "Değişim", 110, siralamaAlani: "DegisimSayi");
            KolonEkle(gvVarliklar, "Kaynak", "Fiyat kaynağı", 250);

            // Yatırımlarım
            YatirimlarSekmesiniOlustur();

            // Grafik
            GrafikSekmesiniOlustur();
        }

        // ================= Yatırımlarım sekmesi =================

        /// <summary>
        /// Gerçekleşmiş tüm alış/satış işlemleri. Salt okunur; kullanıcı yalnızca filtre satırından
        /// sembol ve yöne göre süzebilir. Altta toplamları gösteren özet şeridi vardır.
        /// </summary>
        private void YatirimlarSekmesiniOlustur()
        {
            (gridYatirimlar, gvYatirimlar) = GridOlustur(tabYatirimlar);
            KolonEkle(gvYatirimlar, "Tarih", "Tarih / saat", 150, siralamaAlani: "Zaman", sagaYasla: false);
            KolonEkle(gvYatirimlar, "Sembol", "Sembol", 95);
            KolonEkle(gvYatirimlar, "Yon", "Yön", 70);
            KolonEkle(gvYatirimlar, "Adet", "Adet", 80, siralamaAlani: "AdetSayi");
            KolonEkle(gvYatirimlar, "Fiyat", "İşlem fiyatı", 130, siralamaAlani: "FiyatSayi");
            KolonEkle(gvYatirimlar, "Tutar", "Toplam tutar", 140, siralamaAlani: "TutarSayi");
            KolonEkle(gvYatirimlar, "Komisyon", "Komisyon", 110, siralamaAlani: "KomisyonSayi");

            // En yeni işlem en üstte (Tarih kolonu ham "Zaman" alanına göre sıralanır).
            gvYatirimlar.Columns["Tarih"].SortOrder = DevExpress.Data.ColumnSortOrder.Descending;

            // Filtre satırı: yalnızca Sembol ve Yön kolonlarında; "THY" ya da "Sat" yazınca süzülür.
            gvYatirimlar.OptionsView.ShowAutoFilterRow = true;
            gvYatirimlar.OptionsFilter.AllowFilterEditor = false;
            foreach (GridColumn kolon in gvYatirimlar.Columns)
            {
                bool filtreli = kolon.FieldName is "Sembol" or "Yon";
                kolon.OptionsFilter.AllowAutoFilter = filtreli;
                kolon.OptionsFilter.AllowFilter = filtreli;
                if (filtreli)
                    kolon.OptionsFilter.AutoFilterCondition = AutoFilterCondition.BeginsWith;
            }

            tabYatirimlar.Controls.Add(IslemOzetSeridi());
        }

        /// <summary>Alt özet şeridi: toplam alış, toplam satış, ödenen komisyon, işlem sayısı.</summary>
        private Control IslemOzetSeridi()
        {
            var serit = new PanelControl { Dock = DockStyle.Bottom, Height = 64 };
            var tablo = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Padding = new Padding(8, 2, 8, 2) };
            foreach (float yuzde in new[] { 30f, 30f, 25f, 15f })
                tablo.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, yuzde));
            tablo.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            tablo.Controls.Add(SeritKutusu("Toplam alış", out lblToplamAlis), 0, 0);
            tablo.Controls.Add(SeritKutusu("Toplam satış", out lblToplamSatis), 1, 0);
            tablo.Controls.Add(SeritKutusu("Ödenen komisyon", out lblToplamKomisyon), 2, 0);
            tablo.Controls.Add(SeritKutusu("İşlem sayısı", out lblIslemSayisi), 3, 0);
            serit.Controls.Add(tablo);
            return serit;
        }

        /// <summary>Özet şeridinde başlık (küçük, gri) + değer (orta boy, kalın) kutusu.</summary>
        private static Panel SeritKutusu(string baslik, out LabelControl degerEtiketi)
        {
            var kutu = new Panel { Dock = DockStyle.Fill, Margin = new Padding(4, 2, 4, 2) };
            degerEtiketi = new LabelControl { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, Text = "—" };
            degerEtiketi.Appearance.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            degerEtiketi.Appearance.TextOptions.VAlignment = VertAlignment.Top;

            var baslikEtiketi = new LabelControl { Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.None, Height = 20, Text = baslik };
            baslikEtiketi.Appearance.Font = new Font("Segoe UI", 9f);
            baslikEtiketi.Appearance.ForeColor = Tema.IkincilMetin;

            kutu.Controls.Add(degerEtiketi);
            kutu.Controls.Add(baslikEtiketi);
            return kutu;
        }

        // ================= Grafik sekmesi =================

        private void GrafikSekmesiniOlustur()
        {
            // Üstte varlık seçici ve kısa açıklama.
            var ust = new PanelControl { Dock = DockStyle.Top, Height = 44 };
            var lblSecim = new LabelControl { Text = "Varlık", Location = new Point(10, 14) };
            lblSecim.Appearance.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lueGrafikVarlik = new LookUpEdit { Location = new Point(64, 10), Width = 260 };
            lueGrafikVarlik.Properties.DisplayMember = "Gorunen";
            lueGrafikVarlik.Properties.ValueMember = "Sembol";
            lueGrafikVarlik.Properties.NullText = "Varlık seçin";
            lueGrafikVarlik.Properties.DropDownRows = 15;
            lueGrafikVarlik.Properties.Columns.Add(new LookUpColumnInfo("Sembol", "Sembol", 60));
            lueGrafikVarlik.Properties.Columns.Add(new LookUpColumnInfo("Ad", "Ad", 170));
            // İşaretliyse varlık listesinde yalnızca açık pozisyonu olanlar görünür.
            chkSadecePortfoy = new CheckEdit { Location = new Point(336, 11), Width = 190 };
            chkSadecePortfoy.Properties.Caption = "Sadece portföyümdekiler";

            // Fiyat grafiğinin zaman aralığı: son 24 saat (dakikalık + canlı) veya son 30 iş günü (günlük kapanış).
            rgGrafikAraligi = new RadioGroup { Location = new Point(530, 8), Size = new Size(180, 28) };
            rgGrafikAraligi.Properties.Columns = 2;
            rgGrafikAraligi.Properties.Items.Add(new RadioGroupItem(GrafikAraligi24Saat, "24 saat"));
            rgGrafikAraligi.Properties.Items.Add(new RadioGroupItem(GrafikAraligi30Gun, "30 gün"));
            rgGrafikAraligi.SelectedIndex = 0;

            // Geçmiş doldurmanın durumu ("Fiyat geçmişi tamamlanıyor...", sonra özet); ayrıntılı günlük tooltip'te.
            lblGrafikBilgi = new LabelControl
            {
                Text = "",
                Location = new Point(722, 14),
            };
            lblGrafikBilgi.Appearance.ForeColor = Tema.IkincilMetin;
            ust.Controls.AddRange(new Control[] { lblSecim, lueGrafikVarlik, chkSadecePortfoy, rgGrafikAraligi, lblGrafikBilgi });

            // Altta iki grafik alt alta: seçili varlığın fiyatı ve portföy toplam değeri.
            var bolme = new SplitContainerControl { Dock = DockStyle.Fill, Horizontal = false, SplitterPosition = 300 };
            chartFiyat = CizgiGrafigiOlustur("Fiyat", Tema.Vurgu);
            chartPortfoy = CizgiGrafigiOlustur("Portföy toplam değeri", Tema.Kar);

            // Fiyat grafiğinin sağ üstünde son değer: büyük punto, yönüne göre ▲ yeşil / ▼ kırmızı.
            ttlSonFiyat = new ChartTitle
            {
                Text = "",
                Alignment = StringAlignment.Far,
                Dock = ChartTitleDockStyle.Top,
                Font = new Font("Segoe UI", 18f, FontStyle.Bold),
            };
            chartFiyat.Titles.Add(ttlSonFiyat);

            // Fiyat grafiğinin altında verinin kaynağı ("Kaynak: TCMB (günlük), TCMB + simüle gün içi hareket").
            ttlKaynak = new ChartTitle
            {
                Text = "",
                Alignment = StringAlignment.Near,
                Dock = ChartTitleDockStyle.Bottom,
                Font = new Font("Segoe UI", 9f),
                TextColor = Tema.IkincilMetin,
            };
            chartFiyat.Titles.Add(ttlKaynak);
            bolme.Panel1.Controls.Add(chartFiyat);
            bolme.Panel2.Controls.Add(chartPortfoy);

            tabGrafik.Controls.Add(bolme);
            tabGrafik.Controls.Add(ust);
        }

        /// <summary>Tek seri içeren, zaman eksenli bir çizgi grafik (DevExpress ChartControl).</summary>
        private static ChartControl CizgiGrafigiOlustur(string baslik, Color renk)
        {
            var grafik = new ChartControl { Dock = DockStyle.Fill };
            grafik.Legend.Visibility = DefaultBoolean.False;
            grafik.Titles.Add(new ChartTitle { Text = baslik, Font = new Font("Segoe UI", 11f, FontStyle.Bold) });

            var seri = new Series(baslik, ViewType.Line)
            {
                ArgumentScaleType = ScaleType.DateTime,   // X ekseni: zaman
                ValueScaleType = ScaleType.Numerical,     // Y ekseni: fiyat / değer
            };
            if (seri.View is LineSeriesView cizgi)
            {
                cizgi.Color = renk;
                cizgi.LineStyle.Thickness = 2;
                cizgi.MarkerVisibility = DefaultBoolean.False;
            }
            grafik.Series.Add(seri);
            return grafik;
        }

        /// <summary>Salt okunur, satır ekleme/silme kapalı bir grid oluşturup sekmeye yerleştirir.</summary>
        private static (GridControl grid, GridView gorunum) GridOlustur(XtraTabPage sekme)
        {
            var grid = new GridControl { Dock = DockStyle.Fill };
            var gorunum = new GridView(grid);
            grid.MainView = gorunum;
            grid.ViewCollection.Add(gorunum);
            grid.UseEmbeddedNavigator = false;

            gorunum.OptionsBehavior.Editable = false;
            gorunum.OptionsBehavior.ReadOnly = true;
            gorunum.OptionsBehavior.AllowAddRows = DefaultBoolean.False;
            gorunum.OptionsBehavior.AllowDeleteRows = DefaultBoolean.False;
            gorunum.OptionsBehavior.AutoPopulateColumns = false;   // sadece tanımladığımız kolonlar; "...Sayi" alanları görünmez
            gorunum.OptionsView.NewItemRowPosition = NewItemRowPosition.None;
            gorunum.OptionsView.ShowGroupPanel = false;
            gorunum.OptionsView.ShowIndicator = false;
            gorunum.OptionsSelection.EnableAppearanceFocusedCell = false;
            gorunum.OptionsFind.AlwaysVisible = false;

            // Okunabilirlik: 10pt satır yazısı, kalın başlıklar, daha yüksek satırlar.
            gorunum.Appearance.Row.Font = new Font("Segoe UI", 10f);
            gorunum.Appearance.Row.Options.UseFont = true;
            gorunum.Appearance.HeaderPanel.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            gorunum.Appearance.HeaderPanel.Options.UseFont = true;
            gorunum.RowHeight = 30;
            gorunum.ColumnPanelRowHeight = 32;

            // Sembol kolonu piyasa renginde rozet olarak çizilir (ABD mavi, BIST yeşil, Döviz turuncu).
            gorunum.CustomDrawCell += (_, e) => SembolRozeti.Ciz(gorunum, e);

            sekme.Controls.Add(grid);
            return (grid, gorunum);
        }

        /// <param name="siralamaAlani">
        /// Kolon metin gösteriyorsa sıralama bu ham sayı alanına göre yapılır (yoksa "1.000" &lt; "200" olurdu).
        /// Verilirse kolon sayısal kabul edilip sağa yaslanır.
        /// </param>
        private static void KolonEkle(GridView gorunum, string alan, string baslik, int genislik,
            string? siralamaAlani = null, bool? sagaYasla = null)
        {
            var kolon = new GridColumn
            {
                FieldName = alan,
                Caption = baslik,
                Visible = true,
                VisibleIndex = gorunum.Columns.Count,
                Width = genislik,
            };
            if (siralamaAlani is not null)
                kolon.FieldNameSortGroup = siralamaAlani;
            if (sagaYasla ?? siralamaAlani is not null)
            {
                // Sayılar sağa yaslanır (basamaklar alt alta gelsin). UseTextOptions olmadan ayar uygulanmaz.
                kolon.AppearanceCell.Options.UseTextOptions = true;
                kolon.AppearanceCell.TextOptions.HAlignment = HorzAlignment.Far;
                kolon.AppearanceHeader.Options.UseTextOptions = true;
                kolon.AppearanceHeader.TextOptions.HAlignment = HorzAlignment.Far;
            }
            gorunum.Columns.Add(kolon);
        }
    }
}
