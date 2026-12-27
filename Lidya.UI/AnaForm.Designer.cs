#nullable enable
﻿using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraCharts;
using DevExpress.XtraTab;
using Lidya.Domain.Enums;
using Lidya.UI.Sunum;

namespace Lidya.UI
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
        private LookUpEdit lueSimulasyon = null!;          // kayıtlı simülasyonlar; seçilince ona geçilir
        private SimpleButton btnSimulasyonlar = null!;     // "Simülasyonlar" yönetim penceresi
        private SimpleButton btnPdfRaporu = null!;         // portföy raporunu PDF olarak kaydeder

        // ---- Sağ panel: emir formu ----
        private XtraScrollableControl panelSag = null!;   // pencere kısaysa kayar, hiçbir şey kesilmez
        private LookUpEdit lueVarlik = null!;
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
        private SeciliVarlikKarti kartSeciliVarlik = null!;

        /// <summary>Sağ paneldeki kontroller, yukarıdan aşağı sırasıyla ve her birinin üstündeki boşlukla.</summary>
        private readonly List<(Control Kontrol, int UstBosluk)> _sagPanelSirasi = new();

        // ---- Alt panel: uyarı ve kaynak ----
        private PanelControl panelAlt = null!;
        private LabelControl lblUyari = null!;
        private LabelControl lblKaynak = null!;
        private LabelControl lblGuncelleme = null!;   // "Son güncelleme 19:15:14" (sağda, kaynak bilgisinden ayrı)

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
        // Portföy, Emirler ve Varlıklar sekmelerinin koşullu özet şeritlerindeki değer etiketleri.
        private LabelControl[] ozetPortfoy = null!;
        private LabelControl[] ozetEmirler = null!;
        private LabelControl[] ozetVarliklar = null!;
        private LabelControl lblToplamAlis = null!;
        private LabelControl lblToplamSatis = null!;
        private LabelControl lblToplamKomisyon = null!;
        private LabelControl lblIslemSayisi = null!;

        // ---- Grafik sekmesi ----
        private XtraTabPage tabGrafik = null!;

        // ---- Asistan sekmesi (içeriği AnaForm kurucusunda, servis hazır olunca eklenir: AsistanPaneli) ----
        private XtraTabPage tabAsistan = null!;
        private LookUpEdit lueGrafikVarlik = null!;
        private CheckEdit chkSadecePortfoy = null!;
        private ChartControl chartFiyat = null!;
        private ChartControl chartPortfoy = null!;
        private ChartTitle ttlSonFiyat = null!;
        private ChartTitle ttlKaynak = null!;
        private ChartTitle ttlPortfoyNotu = null!;   // "değişim ihmal edilebilir düzeyde" notu
        private Series serAlislar = null!;
        private Series serSatislar = null!;
        private RadioGroup rgGrafikAraligi = null!;
        private LabelControl lblGrafikBilgi = null!;

        private System.Windows.Forms.Timer tmrAkis = null!;
        private System.Windows.Forms.Timer tmrVurgu = null!;
        private System.Windows.Forms.Timer tmrDikkat = null!;

        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            SuspendLayout();

            Text = "Lidya — Portföy ve Emir Simülatörü";
            ClientSize = new Size(1240, 800);
            EnKucukBoyutuAyarla();
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;

            UstPaneliOlustur();
            SagPaneliOlustur();
            AltPaneliOlustur();
            SekmeleriOlustur();

            tmrAkis = new System.Windows.Forms.Timer(components) { Interval = Lidya.Business.Fiyat.OynaklikAyarlari.AkisTuruMilisaniye };   // 3 sn; varsayılan tur dakikası da buradan türer
            tmrVurgu = new System.Windows.Forms.Timer(components) { Interval = 50 };   // satır vurgusunun sönmesi için yeniden çizim
            tmrDikkat = new System.Windows.Forms.Timer(components) { Interval = 400 };   // "Emir ver" düğmesinin kısa yanıp sönmesi

            // Dock sırası: WinForms son eklenen kontrolü ÖNCE yerleştirir.
            // Üst ve alt panel tam genişlik alsın, sağ panel ortada kalan yüksekliği, sekmeler geri kalanı.
            Controls.Add(tabAna);
            Controls.Add(panelSag);
            Controls.Add(panelAlt);
            Controls.Add(panelUst);

            ResumeLayout(false);
        }

        /// <summary>Ana pencerenin en küçük boyutu, 96 DPI pikseliyle (ekranın ölçeğiyle büyür).</summary>
        private static readonly Size EnKucukBoyut = new(1280, 720);

        /// <summary>
        /// En küçük pencere boyutu: 1280×720, ekranın ölçeğiyle (%125'te 1600×900). Bu boyutta da her sekme, Asistan'ın
        /// mesaj kutusu ve sağ panel tamamen görünür. Ekranın çalışma alanı daha küçükse (ör. %150 ölçekli dizüstü)
        /// çalışma alanı sınır olur; pencere ekrandan taşmaz.
        /// </summary>
        private void EnKucukBoyutuAyarla()
        {
            var alan = Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize = new Size(Math.Min(Olcekle(EnKucukBoyut.Width), alan.Width),
                                   Math.Min(Olcekle(EnKucukBoyut.Height), alan.Height));
        }

        // ================= Üst panel =================

        /// <summary>Üst panelin ve sekme içeriklerinin ortak sol/sağ kenar boşluğu (piksel).</summary>
        internal const int KenarBoslugu = 14;

        /// <summary>Özet kartları arasındaki boşluk (piksel).</summary>
        private const int KartAraligi = 10;

        /// <summary>
        /// Üst panel iki satırdır: üstte araç şeridi (solda simülasyon seçici, sağda Para yatır / Para çek; hepsi aynı
        /// yükseklikte ve aynı hizada), altta eşit genişlikte dört özet kartı. İki satır aynı sol/sağ kenardan başlar.
        /// </summary>
        private void UstPaneliOlustur()
        {
            panelUst = new PanelControl
            {
                Dock = DockStyle.Top,
                Height = 128,
                BorderStyle = BorderStyles.NoBorder,
                // Kartların dış boşluğu (KartAraligi / 2) kenar boşluğundan düşülür: kart kenarı araç şeridiyle aynı hizada olur.
                Padding = new Padding(KenarBoslugu - KartAraligi / 2, 0, KenarBoslugu - KartAraligi / 2, 10),
            };

            var kartlar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
            for (int i = 0; i < 4; i++)
                kartlar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));   // dört kart eşit genişlikte
            kartlar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            kartlar.Controls.Add(OzetKarti("Portföy değeri", out lblPortfoyDegeri), 0, 0);
            kartlar.Controls.Add(OzetKarti("Nakit bakiye", out lblNakit), 1, 0);
            kartlar.Controls.Add(OzetKarti("Toplam kâr/zarar", out lblKarZarar), 2, 0);
            kartlar.Controls.Add(OzetKarti("Bekleyen emir", out lblBekleyenEmir), 3, 0);

            // Dock sırası: önce Fill (kartlar), sonra Top (araç şeridi) eklenir; şerit üstte yerini alır.
            panelUst.Controls.Add(kartlar);
            panelUst.Controls.Add(AracSeridi());
        }

        /// <summary>Araç şeridindeki kontrollerin ortak yüksekliği (seçici ve düğmeler aynı boyda).</summary>
        private const int AracYuksekligi = 28;

        /// <summary>Üst panelin en üstündeki şerit: solda "Simülasyon: [liste] [Simülasyonlar…]", sağda PDF raporu ve para düğmeleri.</summary>
        private Control AracSeridi()
        {
            var serit = new Panel { Dock = DockStyle.Top, Height = 46 };

            var baslik = new LabelControl { Text = "Simülasyon", AutoSizeMode = LabelAutoSizeMode.Horizontal };
            baslik.Appearance.Font = Yazilar.Etiket;
            baslik.Appearance.ForeColor = Tema.IkincilMetin;

            lueSimulasyon = new LookUpEdit { Width = 260 };
            lueSimulasyon.Properties.DisplayMember = nameof(SimulasyonSecenegi.Ad);
            lueSimulasyon.Properties.ValueMember = nameof(SimulasyonSecenegi.Id);
            lueSimulasyon.Properties.Columns.Add(new LookUpColumnInfo(nameof(SimulasyonSecenegi.Ad), "Ad"));
            lueSimulasyon.Properties.ShowHeader = false;
            lueSimulasyon.Properties.ShowFooter = false;
            lueSimulasyon.Properties.NullText = "—";
            lueSimulasyon.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;   // yalnızca listeden seçilir
            lueSimulasyon.Properties.Appearance.Font = new Font("Segoe UI Semibold", 10f);
            lueSimulasyon.Properties.AppearanceDropDown.Font = new Font("Segoe UI", 10f);
            lueSimulasyon.Properties.AutoHeight = false;
            lueSimulasyon.Height = AracYuksekligi;
            lueSimulasyon.ToolTip = "Kayıtlı simülasyonlar. Seçtiğinizde o simülasyona geçilir.";

            btnSimulasyonlar = new SimpleButton { Text = "Simülasyonlar…", Size = new Size(140, AracYuksekligi) };
            btnSimulasyonlar.ToolTip = "Tüm simülasyonları listele: aç, yeniden adlandır, sil, yeni başlat.";

            btnPdfRaporu = new SimpleButton { Text = "PDF raporu al", Size = new Size(124, AracYuksekligi) };
            btnPdfRaporu.ToolTip = "Açık simülasyonun portföy raporunu PDF dosyası olarak kaydet.";

            btnParaYatir = new SimpleButton { Text = "Para yatır", Size = new Size(104, AracYuksekligi) };
            btnParaCek = new SimpleButton { Text = "Para çek", Size = new Size(104, AracYuksekligi) };

            serit.Controls.AddRange(new Control[] { baslik, lueSimulasyon, btnSimulasyonlar, btnPdfRaporu, btnParaYatir, btnParaCek });

            // Konumlar elle verilir: hepsi şeridin dikey ortasına oturur, sol grup ve sağ grup kenar boşluğundan başlar.
            // (Üst panelin Padding'i yalnızca kartlar içindir; şerit tam genişlikte olduğundan kenar boşluğu burada eklenir.)
            void Yerlestir()
            {
                int orta = serit.Height / 2 + 2;
                int Y(Control c) => orta - c.Height / 2;
                int sol = KartAraligi / 2;   // panelin Padding'i zaten KenarBoslugu - KartAraligi/2 kadar içeride
                baslik.Location = new Point(sol, Y(baslik));
                lueSimulasyon.Location = new Point(baslik.Right + 8, Y(lueSimulasyon));
                btnSimulasyonlar.Location = new Point(lueSimulasyon.Right + 8, Y(btnSimulasyonlar));

                int sag = serit.Width - KartAraligi / 2;
                btnParaCek.Location = new Point(sag - btnParaCek.Width, Y(btnParaCek));
                btnParaYatir.Location = new Point(btnParaCek.Left - 8 - btnParaYatir.Width, Y(btnParaYatir));
                btnPdfRaporu.Location = new Point(btnParaYatir.Left - 16 - btnPdfRaporu.Width, Y(btnPdfRaporu));
            }
            serit.Resize += (_, _) => Yerlestir();
            baslik.SizeChanged += (_, _) => Yerlestir();
            Yerlestir();
            return serit;
        }

        /// <summary>
        /// Özet kartı: zeminden bir kademe açık yüzey, ince kenarlık; üstte küçük soluk etiket, altında büyük rakam.
        /// Yüzey ve kenarlık renkleri paletten türetilir (Tema.KartZemini, Tema.Ayrac).
        /// </summary>
        private static PanelControl OzetKarti(string baslik, out LabelControl degerEtiketi)
        {
            var cerceve = KartCercevesi();
            cerceve.Dock = DockStyle.Fill;
            cerceve.Margin = new Padding(KartAraligi / 2, 0, KartAraligi / 2, 0);
            var kart = (PanelControl)cerceve.Controls[0];
            kart.Padding = new Padding(14, 9, 14, 6);

            degerEtiketi = new LabelControl
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Text = "—",
            };
            degerEtiketi.Appearance.Font = Yazilar.KartDegeri;
            degerEtiketi.Appearance.TextOptions.VAlignment = VertAlignment.Top;
            degerEtiketi.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;   // dar pencerede "…" (tamamı ipucunda)

            var baslikEtiketi = new LabelControl
            {
                Dock = DockStyle.Top,
                AutoSizeMode = LabelAutoSizeMode.None,
                Height = 22,
                Text = baslik,
            };
            baslikEtiketi.Appearance.Font = Yazilar.Etiket;
            baslikEtiketi.Appearance.ForeColor = Tema.IkincilMetin;

            // Fill önce eklenir ki Top başlık üstte yerini alsın.
            kart.Controls.Add(degerEtiketi);
            kart.Controls.Add(baslikEtiketi);
            return cerceve;
        }

        /// <summary>
        /// Kart kabuğu: dışta 1 px ayraç rengi (kenarlık), içte kart yüzeyi. Kenarlıklı PanelControl'de skin arka plan
        /// rengini yok saydığı için iki kenarlıksız panel kullanılır; renkler yine paletten gelir. İçerik iç panele eklenir
        /// (Controls[0]).
        /// </summary>
        internal static PanelControl KartCercevesi()
        {
            var cerceve = new PanelControl { BorderStyle = BorderStyles.NoBorder, Padding = new Padding(1) };
            cerceve.Appearance.BackColor = Tema.Ayrac;
            cerceve.Appearance.Options.UseBackColor = true;

            var yuzey = new PanelControl { BorderStyle = BorderStyles.NoBorder, Dock = DockStyle.Fill };
            yuzey.Appearance.BackColor = Tema.KartZemini;
            yuzey.Appearance.Options.UseBackColor = true;
            cerceve.Controls.Add(yuzey);
            return cerceve;
        }

        // ================= Sağ panel: emir formu =================

        // Sağ panelin dikey ritmi: üç sabit boşluk. Her alanın etiketi alanına 4 px, alanlar birbirine 10 px,
        // bölümler (emir formu / seçili varlık / simülasyon) birbirine 18 px uzaklıkta.
        private const int EtiketAlanArasi = 4;
        private const int AlanArasi = 10;
        private const int BolumArasi = 18;

        /// <summary>Sağ paneldeki giriş kutularının ve seçim gruplarının ortak yüksekliği (piksel).</summary>
        private const int AlanYuksekligi = 28;

        /// <summary>Seçili varlık kartının çerçevesi (1 px ayraç rengi); kartın kendisi içindedir.</summary>
        private PanelControl kartCercevesi = null!;

        private void SagPaneliOlustur()
        {
            // Genişlik ekranın ölçeğiyle büyür (%125'te 358 px): yazılar ölçeklendiği için sabit 286 px'te metinler sıkışırdı.
            // Yalnızca dikey kaydırma: içerik panel genişliğinde satır kırar, yatay çubuk çıkmaz.
            panelSag = new XtraScrollableControl { Dock = DockStyle.Right, Width = Olcekle(SagPanelGenisligi) };
            panelSag.HorizontalScroll.Visible = false;

            // Kontroller burada sırayla eklenir; konumlarını SagPaneliYerlestir verir (üst üste, sabit boşluklarla).
            // Böylece önizleme boşken yer kaplamaz ve formla butonlar arasında boşluk kalmaz.
            void Ekle(Control kontrol, int ustBosluk)
            {
                _sagPanelSirasi.Add((kontrol, ustBosluk));
                panelSag.Controls.Add(kontrol);
            }
            void Alan(string etiket, Control kontrol, int ustBosluk = AlanArasi)
            {
                Ekle(AlanEtiketi(etiket), ustBosluk);
                Ekle(kontrol, EtiketAlanArasi);
            }

            Ekle(BolumBasligi("Emir ver"), 12);

            // Varlık seçimi
            lueVarlik = new LookUpEdit();
            lueVarlik.Properties.DisplayMember = "Gorunen";
            lueVarlik.Properties.ValueMember = "Sembol";
            lueVarlik.Properties.NullText = "Varlık seçin";
            lueVarlik.Properties.DropDownRows = 15;
            lueVarlik.Properties.PopupWidth = 360;
            lueVarlik.Properties.Columns.Add(new LookUpColumnInfo("Sembol", "Sembol", 60));
            lueVarlik.Properties.Columns.Add(new LookUpColumnInfo("Ad", "Ad", 170));
            lueVarlik.Properties.Columns.Add(new LookUpColumnInfo("GuncelFiyat", "Fiyat", 100));
            lueVarlik.Properties.Columns.Add(new LookUpColumnInfo("ParaBirimi", "Birim", 50));
            Alan("Varlık", AlanYuksekliginde(lueVarlik), ustBosluk: 10);

            // Yön
            rgYon = new RadioGroup { Height = AlanYuksekligi };
            rgYon.Properties.Columns = 2;
            rgYon.Properties.Items.Add(new RadioGroupItem(EmirYonu.Al, "Al"));
            rgYon.Properties.Items.Add(new RadioGroupItem(EmirYonu.Sat, "Sat"));
            rgYon.SelectedIndex = 0;
            Alan("Yön", rgYon);

            // Emir türü
            cmbEmirTuru = new ComboBoxEdit();
            cmbEmirTuru.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;   // sadece listeden seçilir
            cmbEmirTuru.Properties.Items.AddRange(new[] { EmirTuruPiyasa, EmirTuruLimit, EmirTuruStop });
            cmbEmirTuru.SelectedIndex = 0;
            Alan("Emir türü", AlanYuksekliginde(cmbEmirTuru));

            // Miktar: adet mi, tutar mı? (Etiketsiz seçim grubu; altındaki "Adet"/"Tutar" etiketi buna göre değişir.)
            rgMiktarTuru = new RadioGroup { Height = AlanYuksekligi };
            rgMiktarTuru.Properties.Columns = 2;
            rgMiktarTuru.Properties.Items.Add(new RadioGroupItem(MiktarAdet, "Adet ile"));
            rgMiktarTuru.Properties.Items.Add(new RadioGroupItem(MiktarTutar, "Tutar ile"));
            rgMiktarTuru.SelectedIndex = 0;
            Ekle(rgMiktarTuru, AlanArasi);

            lblMiktar = AlanEtiketi("Adet");
            Ekle(lblMiktar, AlanArasi);
            txtAdet = new TextEdit();
            txtAdet.Properties.NullValuePrompt = "örn. 10";
            Ekle(AlanYuksekliginde(txtAdet), EtiketAlanArasi);

            // Fiyat (limit / stop)
            txtFiyat = new TextEdit();
            txtFiyat.Properties.NullValuePrompt = "Varlığın para biriminde; piyasa emrinde boş";
            txtFiyat.ToolTip = "Limit ve stop emirlerinde tetik fiyatı, varlığın kendi para biriminde (USD / TRY).";
            Alan("Fiyat (limit / stop)", AlanYuksekliginde(txtFiyat));

            // Önizleme: kaç adet, tahmini maliyet (komisyon dahil), işlem sonrası nakit. Boşken gizli, doluyken metni kadar.
            // Yüksekliği SagPaneliYerlestir ölçer (otomatik boyuta bırakılmaz: metin değişince eski yükseklikte kalıp kesiliyordu).
            lblOnizleme = new LabelControl { AutoSizeMode = LabelAutoSizeMode.None, Text = "", Visible = false };
            lblOnizleme.Appearance.TextOptions.WordWrap = WordWrap.Wrap;
            lblOnizleme.Appearance.TextOptions.VAlignment = VertAlignment.Top;
            lblOnizleme.Padding = new Padding(2);
            Ekle(lblOnizleme, AlanArasi);

            // Birincil eylem: dolgulu, skin'in "Primary" (vurgu) rengiyle. Renk elle seçilmez; DXSkinColors paletten gelir.
            btnEmirVer = new SimpleButton { Text = "Emir ver", Height = 36 };
            btnEmirVer.Appearance.Font = Yazilar.BirincilDugme;
            btnEmirVer.Appearance.BackColor = DevExpress.LookAndFeel.DXSkinColors.FillColors.Primary;
            btnEmirVer.Appearance.Options.UseBackColor = true;
            Ekle(btnEmirVer, AlanArasi);

            // Durum mesajı (tek ve güncel): düğmenin hemen altında, metni kadar yer kaplar, satır kırar; yüksekliği ölçülür.
            lblHata = new LabelControl { AutoSizeMode = LabelAutoSizeMode.None, Text = "" };
            lblHata.Appearance.TextOptions.WordWrap = WordWrap.Wrap;
            lblHata.Appearance.TextOptions.VAlignment = VertAlignment.Top;
            lblHata.Appearance.Font = Yazilar.Etiket;   // yardımcı metin kademesi
            lblHata.Appearance.ForeColor = Tema.Zarar;
            Ekle(lblHata, 6);

            // Seçili varlığın özeti: içeriği kadar yer kaplar (varlık seçili değilken küçük kalır).
            kartSeciliVarlik = new SeciliVarlikKarti { Dock = DockStyle.Fill };
            kartCercevesi = new PanelControl { BorderStyle = BorderStyles.NoBorder, Padding = new Padding(1) };
            kartCercevesi.Appearance.BackColor = Tema.Ayrac;
            kartCercevesi.Appearance.Options.UseBackColor = true;
            kartCercevesi.Controls.Add(kartSeciliVarlik);
            Ekle(kartCercevesi, BolumArasi);

            // İkincil eylemler (simülasyonun kendisiyle ilgili): çerçeveli, sakin düğmeler; emir formundan ayrı bir bölüm.
            Ekle(BolumBasligi("Simülasyon"), BolumArasi);
            btnAkis = new SimpleButton { Text = "Fiyat akışını başlat", Height = 32 };
            Ekle(btnAkis, 10);

            // Yeni simülasyon: kullanıcı istediği tutarla (20 bin, 500 bin...) baştan başlar; eski simülasyon kayıtlı kalır.
            btnYeniSimulasyon = new SimpleButton { Text = "Yeni simülasyon başlat…", Height = 32 };
            btnYeniSimulasyon.ToolTip = "Başlangıç tutarını siz belirlersiniz; mevcut simülasyon silinmez.";
            Ekle(btnYeniSimulasyon, 8);

            // Metin değişince önizleme/mesaj yüksekliği değişir: yerleşim yeniden hesaplanır.
            kartSeciliVarlik.IcerikYuksekligiDegisti += (_, _) => SagPaneliYerlestir();
            lblOnizleme.TextChanged += (_, _) => SagPaneliYerlestir();
            lblHata.TextChanged += (_, _) => SagPaneliYerlestir();
            panelSag.Resize += (_, _) => SagPaneliYerlestir();
            SagPaneliYerlestir();
        }

        /// <summary>Form alanının adı: küçük ve soluk (tüm alan etiketleri aynı kademede).</summary>
        private static LabelControl AlanEtiketi(string metin)
        {
            // Panel genişliğinde sarılır: uzun etiket yatay kaydırma çubuğu çıkarmaz.
            var etiket = new LabelControl { Text = metin, AutoSizeMode = LabelAutoSizeMode.Vertical };
            etiket.Appearance.TextOptions.WordWrap = WordWrap.Wrap;
            etiket.Appearance.Font = Yazilar.Etiket;
            etiket.Appearance.ForeColor = Tema.IkincilMetin;
            return etiket;
        }

        /// <summary>Sağ paneldeki bölüm başlığı ("Emir ver", "Simülasyon").</summary>
        private static LabelControl BolumBasligi(string metin)
        {
            var etiket = new LabelControl { Text = metin };
            etiket.Appearance.Font = Yazilar.BolumBasligi;
            return etiket;
        }

        /// <summary>Düzenleyicinin yüksekliğini yazı boyuna göre değil, ortak alan yüksekliğine sabitler.</summary>
        private static T AlanYuksekliginde<T>(T duzenleyici) where T : BaseEdit
        {
            duzenleyici.Properties.AutoHeight = false;
            duzenleyici.Height = AlanYuksekligi;
            return duzenleyici;
        }

        /// <summary>
        /// Sağ paneldeki kontrolleri yukarıdan aşağı, sabit boşluklarla dizer; boş önizleme ve boş mesaj yer kaplamaz.
        /// Seçili varlık kartı içeriği kadar yüksektir; panel yukarıdan aşağı boşluksuz akar.
        /// </summary>
        private void SagPaneliYerlestir()
        {
            if (_yerlesiyor)
                return;   // yerleşim sırasında oluşan boyut olayları tekrar tetiklemesin
            _yerlesiyor = true;
            try
            {
                const int sol = 14;
                // Dikey kaydırma çubuğunun yeri her zaman ayrılır: çubuk çıkınca içerik daralıp yatay çubuk da çıkmasın.
                int genislik = panelSag.Width - 2 * sol - SystemInformation.VerticalScrollBarWidth;
                int kayma = panelSag.AutoScrollPosition.Y;   // panel kaydırılmışsa konumlar ona göre (negatif)
                int y = 0;

                lblOnizleme.Visible = !string.IsNullOrWhiteSpace(lblOnizleme.Text);   // boş önizleme yer kaplamaz
                lblHata.Visible = !string.IsNullOrWhiteSpace(lblHata.Text);   // boş mesaj yer kaplamaz
                kartCercevesi.Height = kartSeciliVarlik.IcerikYuksekligi + kartCercevesi.Padding.Vertical;

                foreach (var (kontrol, ustBosluk) in _sagPanelSirasi)
                {
                    if (!kontrol.Visible && (kontrol == lblOnizleme || kontrol == lblHata))
                        continue;

                    y += ustBosluk;
                    kontrol.Width = genislik;   // önce genişlik: sarılan etiketlerin yüksekliği buna göre hesaplanır
                    if (kontrol == lblOnizleme || kontrol == lblHata)
                        kontrol.Height = MetinYuksekligi((LabelControl)kontrol, genislik);
                    kontrol.Location = new Point(sol, y + kayma);
                    y += kontrol.Height;
                }
            }
            finally
            {
                _yerlesiyor = false;
            }
        }

        private bool _yerlesiyor;

        /// <summary>Sağ panelin 96 DPI'daki genişliği.</summary>
        private const int SagPanelGenisligi = 286;

        /// <summary>96 DPI için verilen pikseli ekranın ölçeğine çevirir (%125'te 286 → 358).</summary>
        private int Olcekle(int piksel) => (int)Math.Round(piksel * DeviceDpi / 96.0);

        /// <summary>
        /// Satır kıran etiketin verilen genişlikte tüm metni göstermek için gereken yüksekliği. Metin, etiketin çizdiği
        /// yazıyla ölçülür; böylece "Nakit yetersiz…" gibi uzun uyarıların üst ya da alt satırı kesilmez.
        /// </summary>
        private static int MetinYuksekligi(LabelControl etiket, int genislik)
        {
            const TextFormatFlags bicim = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
            int metinGenisligi = Math.Max(20, genislik - etiket.Padding.Horizontal);
            var yazi = etiket.Appearance.GetFont();
            int metin = TextRenderer.MeasureText(etiket.Text, yazi, new Size(metinGenisligi, int.MaxValue), bicim).Height;
            return metin + etiket.Padding.Vertical + 4;
        }

        // ================= Alt panel =================

        /// <summary>
        /// Alt durum çubuğu iki bölge: solda uyarı (her zaman tam görünür), sağda kaynak bilgisi ve son güncelleme saati.
        /// Kaynak bilgisi aradaki alanı doldurur; pencere daralınca daha kısa biçimine geçer (bkz. KaynakMetniniSigdir),
        /// en kısası da sığmazsa "…" ile kısalır. Tam metin ipucundadır.
        /// </summary>
        private void AltPaneliOlustur()
        {
            panelAlt = new PanelControl
            {
                Dock = DockStyle.Bottom,
                Height = 28,
                BorderStyle = BorderStyles.NoBorder,
                Padding = new Padding(KenarBoslugu, 0, KenarBoslugu, 0),
            };

            lblUyari = new LabelControl
            {
                Dock = DockStyle.Left,
                Text = "Eğitim amaçlı simülasyondur. Gerçek alım satım yapılmaz, yatırım tavsiyesi değildir.",
            };
            lblUyari.Appearance.ForeColor = Tema.Uyari;   // koyu zeminde en az 7:1 kontrast
            lblUyari.Appearance.Font = new Font("Segoe UI Semibold", 9f);
            lblUyari.Appearance.TextOptions.VAlignment = VertAlignment.Center;
            // Genişlik metne göre ölçülür, yükseklik çubuğun tamamı: metin diğer bölgelerle aynı dikey ortada durur.
            lblUyari.AutoSizeMode = LabelAutoSizeMode.None;
            lblUyari.Width = TextRenderer.MeasureText(lblUyari.Text, lblUyari.Appearance.Font).Width + 4;

            // Uyarı ile kaynak bilgisi arasında en az bu kadar boşluk kalır.
            var aralik = new Panel { Dock = DockStyle.Left, Width = 32, BackColor = Color.Transparent };

            lblGuncelleme = new LabelControl { Dock = DockStyle.Right, Text = "", AutoSizeMode = LabelAutoSizeMode.None };
            lblGuncelleme.Appearance.Font = Yazilar.Etiket;
            lblGuncelleme.Appearance.ForeColor = Tema.IkincilMetin;
            lblGuncelleme.Appearance.TextOptions.VAlignment = VertAlignment.Center;
            lblGuncelleme.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
            // Sabit genişlik ("Son güncelleme 00:00:00" + kaynak metniyle arası): saat her değiştiğinde kaynak metni kaymaz.
            lblGuncelleme.Width = TextRenderer.MeasureText("Son güncelleme 00:00:00", Yazilar.Etiket).Width + 20;

            lblKaynak = new LabelControl { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, Text = "Fiyat kaynağı: —" };
            lblKaynak.Appearance.Font = Yazilar.Etiket;
            lblKaynak.Appearance.ForeColor = Tema.IkincilMetin;
            lblKaynak.Appearance.TextOptions.VAlignment = VertAlignment.Center;
            lblKaynak.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
            lblKaynak.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
            lblKaynak.Resize += (_, _) => KaynakMetniniSigdir();

            // Dock sırası: Fill önce eklenir; sonra sağdaki saat, soldaki uyarı ve aralık yerini alır.
            panelAlt.Controls.Add(lblKaynak);
            panelAlt.Controls.Add(lblGuncelleme);
            panelAlt.Controls.Add(aralik);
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
            tabAsistan = new XtraTabPage { Text = "Asistan" };
            tabAna.TabPages.AddRange(new[] { tabPortfoy, tabEmirler, tabYatirimlar, tabVarliklar, tabGrafik, tabAsistan });

            // Sekme başlıkları: 11 pt, seçili sekme yarı kalın (Yazilar kademeleri).
            tabAna.AppearancePage.Header.Font = Yazilar.Sekme;
            tabAna.AppearancePage.Header.Options.UseFont = true;
            tabAna.AppearancePage.HeaderActive.Font = Yazilar.SekmeSecili;
            tabAna.AppearancePage.HeaderActive.Options.UseFont = true;
            tabAna.AppearancePage.HeaderHotTracked.Font = Yazilar.Sekme;
            tabAna.AppearancePage.HeaderHotTracked.Options.UseFont = true;

            // Her sekmenin içeriği aynı kenar boşluğundan başlar (üst panel ve sağ panelle aynı: KenarBoslugu).
            // Asistan sekmesi bu boşluğu kendi içinde uygular (AsistanPaneli.Kenar aynı sabittir), onunki sıfır.
            foreach (XtraTabPage sekme in tabAna.TabPages)
                sekme.Padding = sekme == tabAsistan ? Padding.Empty : new Padding(KenarBoslugu);

            // Portföy
            (gridPortfoy, gvPortfoy) = GridOlustur(tabPortfoy, "Henüz pozisyonunuz yok.",
                BosDurumIpucu, "svgimages/chart/charttype_pie.svg");
            KolonEkle(gvPortfoy, "Sembol", "Sembol", 95);
            KolonEkle(gvPortfoy, "Adet", "Adet", 80, siralamaAlani: "AdetSayi");
            KolonEkle(gvPortfoy, "GuncelFiyat", "Güncel fiyat", 110, siralamaAlani: "GuncelFiyatSayi");
            KolonEkle(gvPortfoy, "OrtalamaMaliyet", "Ort. maliyet", 110, siralamaAlani: "OrtalamaMaliyetSayi");
            KolonEkle(gvPortfoy, "Maliyet", "Toplam maliyet", 130, siralamaAlani: "MaliyetSayi");
            KolonEkle(gvPortfoy, "GuncelDeger", "Güncel değer", 130, siralamaAlani: "GuncelDegerSayi");
            KolonEkle(gvPortfoy, "KarZarar", "Kâr/Zarar", 120, siralamaAlani: "KarZararSayi");
            KolonEkle(gvPortfoy, "KarZararYuzdesi", "K/Z %", 95, siralamaAlani: "KarZararYuzdesiSayi");

            // Emirler
            (gridEmirler, gvEmirler) = GridOlustur(tabEmirler, "Henüz emir yok.",
                BosDurumIpucu, "svgimages/business%20objects/bo_order.svg");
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
            KolonEkle(gvEmirler, "Aciklama", "Açıklama", 220);   // iptal edilen emrin nedeni

            // Varlıklar
            (gridVarliklar, gvVarliklar) = GridOlustur(tabVarliklar, "Varlıklar yükleniyor…");
            KolonEkle(gvVarliklar, "Sembol", "Sembol", 95);
            KolonEkle(gvVarliklar, "Ad", "Ad", 170);
            KolonEkle(gvVarliklar, "Piyasa", "Piyasa", 60);
            KolonEkle(gvVarliklar, "Tur", "Tür", 60);
            KolonEkle(gvVarliklar, "ParaBirimi", "Birim", 70);
            KolonEkle(gvVarliklar, "GuncelFiyat", "Güncel fiyat", 120, siralamaAlani: "GuncelFiyatSayi");
            KolonEkle(gvVarliklar, "Degisim", "Değişim", 110, siralamaAlani: "DegisimSayi");
            KolonEkle(gvVarliklar, "Kaynak", "Fiyat kaynağı", 250);

            // Özet şeritleri: yalnızca satırlar ferahlayıp altta hâlâ boşluk kaldığında görünür (bkz. GridOkunabilirligi).
            OzetSeridiEkle(tabPortfoy, gvPortfoy, out ozetPortfoy, "Toplam pozisyon değeri", "Toplam kâr/zarar", "Pozisyon sayısı");
            OzetSeridiEkle(tabEmirler, gvEmirler, out ozetEmirler, "Bekleyen", "Gerçekleşen", "İptal edilen");
            OzetSeridiEkle(tabVarliklar, gvVarliklar, out ozetVarliklar, "Bugün yükselen / düşen", "En çok artan", "En çok azalan");
            // Yatırımlarım
            YatirimlarSekmesiniOlustur();

            // Grafik
            GrafikSekmesiniOlustur();

            // Hesap para birimindeki kolonların başlıkları ("Güncel değer (TRY)"); simülasyon değişince yeniden yazılır.
            ParaBirimiBasliklariniYaz(ParaBirimi.TRY);
        }

        /// <summary>
        /// Hesap para birimindeki kolonların başlığına birimi yazar ("Toplam maliyet (TRY)"); bu kolonların hücrelerinde
        /// yalnızca sayı vardır. Varlığın kendi para birimindeki kolonlar (fiyatlar; USD ve TRY karışık) birimi hücrede tutar.
        /// </summary>
        private void ParaBirimiBasliklariniYaz(ParaBirimi birim)
        {
            void Yaz(GridView gorunum, string alan, string baslik)
            {
                gorunum.Columns[alan].Caption = SatirDonusturucu.BirimliBaslik(baslik, birim);
                GridOkunabilirligi.KolonlariYenidenOlc(gorunum);   // başlık uzadı: kolon genişlikleri yeniden ölçülsün
            }

            Yaz(gvPortfoy, "OrtalamaMaliyet", "Ort. maliyet");
            Yaz(gvPortfoy, "Maliyet", "Toplam maliyet");
            Yaz(gvPortfoy, "GuncelDeger", "Güncel değer");
            Yaz(gvPortfoy, "KarZarar", "Kâr/Zarar");
            Yaz(gvEmirler, "NetTutar", "Net tutar");
            Yaz(gvYatirimlar, "Tutar", "Toplam tutar");
            Yaz(gvYatirimlar, "Komisyon", "Komisyon");
        }

        // ================= Yatırımlarım sekmesi =================

        /// <summary>
        /// Gerçekleşmiş tüm alış/satış işlemleri. Salt okunur; kullanıcı başlıklardaki filtre düğmesiyle
        /// sembol ve yöne göre süzebilir. Altta toplamları gösteren özet şeridi vardır.
        /// </summary>
        private void YatirimlarSekmesiniOlustur()
        {
            (gridYatirimlar, gvYatirimlar) = GridOlustur(tabYatirimlar, "Henüz gerçekleşmiş işlem yok.",
                BosDurumIpucu, "svgimages/business%20objects/bo_audit_changehistory.svg");
            KolonEkle(gvYatirimlar, "Tarih", "Tarih / saat", 150, siralamaAlani: "Zaman", sagaYasla: false);
            KolonEkle(gvYatirimlar, "Sembol", "Sembol", 95);
            KolonEkle(gvYatirimlar, "Yon", "Yön", 70);
            KolonEkle(gvYatirimlar, "Adet", "Adet", 80, siralamaAlani: "AdetSayi");
            KolonEkle(gvYatirimlar, "Fiyat", "İşlem fiyatı", 130, siralamaAlani: "FiyatSayi");
            KolonEkle(gvYatirimlar, "Tutar", "Toplam tutar", 140, siralamaAlani: "TutarSayi");
            KolonEkle(gvYatirimlar, "Komisyon", "Komisyon", 110, siralamaAlani: "KomisyonSayi");

            // En yeni işlem en üstte (Tarih kolonu ham "Zaman" alanına göre sıralanır).
            gvYatirimlar.Columns["Tarih"].SortOrder = DevExpress.Data.ColumnSortOrder.Descending;

            // Otomatik filtre satırı kapalı. Süzme yalnızca Sembol ve Yön başlıklarındaki filtre düğmesiyle;
            // başlığa tıklayarak sıralama tüm kolonlarda açık kalır.
            gvYatirimlar.OptionsView.ShowAutoFilterRow = false;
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

        /// <summary>
        /// Yatırımlarım alt özet şeridi: toplam alış, toplam satış, ödenen komisyon, işlem sayısı.
        /// Bu şerit (önceki istekle) her zaman görünür; diğer sekmelerinki yalnızca yer varken.
        /// </summary>
        private Control IslemOzetSeridi()
        {
            var serit = OzetSeridiOlustur(out var degerler, "Toplam alış", "Toplam satış", "Ödenen komisyon", "İşlem sayısı");
            (lblToplamAlis, lblToplamSatis, lblToplamKomisyon, lblIslemSayisi) = (degerler[0], degerler[1], degerler[2], degerler[3]);
            return serit;
        }

        /// <summary>Sekmenin altına koşullu özet şeridi ekler ve grid'e bağlar (yalnızca altta yer kalınca görünür).</summary>
        private static void OzetSeridiEkle(XtraTabPage sekme, GridView gorunum, out LabelControl[] degerler, params string[] basliklar)
        {
            var serit = OzetSeridiOlustur(out degerler, basliklar);
            sekme.Controls.Add(serit);   // grid'den sonra eklenir: önce yerleşir, altta durur
            GridOkunabilirligi.OzetSeridiBagla(gorunum, serit);
        }

        /// <summary>Eşit genişlikte "başlık + değer" kutularından oluşan alt şerit.</summary>
        private static PanelControl OzetSeridiOlustur(out LabelControl[] degerler, params string[] basliklar)
        {
            var serit = new PanelControl { Dock = DockStyle.Bottom, Height = 64 };
            var tablo = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = basliklar.Length, RowCount = 1, Padding = new Padding(8, 2, 8, 2) };
            tablo.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            degerler = new LabelControl[basliklar.Length];
            for (int i = 0; i < basliklar.Length; i++)
            {
                tablo.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / basliklar.Length));
                tablo.Controls.Add(SeritKutusu(basliklar[i], out degerler[i]), i, 0);
            }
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
            // Üstte varlık seçici ve kısa açıklama. Kenarlıksız şerit: içerik sekmenin kenar boşluğundan (x = 0) başlar,
            // kontroller aynı yükseklikte ve aynı dikey hizada.
            var ust = new PanelControl { Dock = DockStyle.Top, Height = 40, BorderStyle = BorderStyles.NoBorder };
            var lblSecim = new LabelControl { Text = "Varlık" };
            lblSecim.Appearance.Font = Yazilar.Etiket;
            lblSecim.Appearance.ForeColor = Tema.IkincilMetin;
            lueGrafikVarlik = new LookUpEdit { Width = 260 };
            lueGrafikVarlik.Properties.DisplayMember = "Gorunen";
            lueGrafikVarlik.Properties.ValueMember = "Sembol";
            lueGrafikVarlik.Properties.NullText = "Varlık seçin";
            lueGrafikVarlik.Properties.DropDownRows = 15;
            lueGrafikVarlik.Properties.Columns.Add(new LookUpColumnInfo("Sembol", "Sembol", 60));
            lueGrafikVarlik.Properties.Columns.Add(new LookUpColumnInfo("Ad", "Ad", 170));
            AlanYuksekliginde(lueGrafikVarlik);
            // İşaretliyse varlık listesinde yalnızca açık pozisyonu olanlar görünür.
            chkSadecePortfoy = new CheckEdit();
            chkSadecePortfoy.Properties.Caption = "Sadece portföyümdekiler";
            chkSadecePortfoy.Properties.AutoWidth = true;   // genişlik yazıya göre: metin kesilmez

            // Fiyat grafiğinin zaman aralığı: son 24 saat (dakikalık + canlı) veya son 30 iş günü (günlük kapanış).
            rgGrafikAraligi = new RadioGroup { Size = new Size(390, AlanYuksekligi) };   // üç seçenek kesilmeden sığar
            rgGrafikAraligi.Properties.Columns = 3;
            rgGrafikAraligi.Properties.Items.Add(new RadioGroupItem(GrafikAraligi24Saat, "24 saat"));
            rgGrafikAraligi.Properties.Items.Add(new RadioGroupItem(GrafikAraligi30Gun, "30 gün"));
            // Seçili varlıkta hiç alış yoksa pasif olur (bkz. GrafikleriCiz).
            rgGrafikAraligi.Properties.Items.Add(new RadioGroupItem(GrafikAraligiAlimdanBeri, "Alımdan beri"));
            rgGrafikAraligi.SelectedIndex = 0;

            // Geçmiş doldurmanın durumu ("Fiyat geçmişi tamamlanıyor...", sonra özet); ayrıntılı günlük tooltip'te.
            lblGrafikBilgi = new LabelControl { Text = "" };
            lblGrafikBilgi.Appearance.Font = Yazilar.Etiket;
            lblGrafikBilgi.Appearance.ForeColor = Tema.IkincilMetin;
            ust.Controls.AddRange(new Control[] { lblSecim, lueGrafikVarlik, chkSadecePortfoy, rgGrafikAraligi, lblGrafikBilgi });

            // Soldan sağa dizilir; her kontrol 28 px'lik satırın dikey ortasına oturur.
            void UstSeridiYerlestir()
            {
                int Y(Control c) => (AlanYuksekligi - c.Height) / 2;
                lblSecim.Location = new Point(0, Y(lblSecim));
                lueGrafikVarlik.Location = new Point(lblSecim.Right + 8, 0);
                chkSadecePortfoy.Location = new Point(lueGrafikVarlik.Right + 16, Y(chkSadecePortfoy));
                rgGrafikAraligi.Location = new Point(chkSadecePortfoy.Right + 16, 0);
                lblGrafikBilgi.Location = new Point(rgGrafikAraligi.Right + 16, Y(lblGrafikBilgi));
            }
            lblSecim.SizeChanged += (_, _) => UstSeridiYerlestir();
            chkSadecePortfoy.SizeChanged += (_, _) => UstSeridiYerlestir();
            lblGrafikBilgi.SizeChanged += (_, _) => UstSeridiYerlestir();
            UstSeridiYerlestir();

            // Altta iki grafik alt alta: seçili varlığın fiyatı ve portföy toplam değeri. Aralarında boşluk bırakılır:
            // her grafik kendi çerçevesiyle ayrı bir kart gibi durur.
            var bolme = new SplitContainerControl { Dock = DockStyle.Fill, Horizontal = false, SplitterPosition = 320 };
            bolme.Panel2.Padding = new Padding(0, 10, 0, 0);
            chartFiyat = CizgiGrafigiOlustur("Fiyat", Tema.Vurgu);
            chartPortfoy = CizgiGrafigiOlustur("Portföy toplam değeri", Tema.Kar);

            // Fiyat grafiğinin sağ üstünde son değer: büyük punto, yönüne göre ▲ yeşil / ▼ kırmızı.
            ttlSonFiyat = new ChartTitle
            {
                Text = "",
                Alignment = StringAlignment.Far,
                Dock = ChartTitleDockStyle.Top,
                Font = Yazilar.KartDegeri,   // üst paneldeki kart rakamlarıyla aynı kademe
                Indent = 12,
            };
            chartFiyat.Titles.Add(ttlSonFiyat);

            // Gerçekleşmiş işlemler: alış yeşil ▲, satış kırmızı ▼; üzerine gelince ipucu (SeriesPoint.ToolTipHint).
            serAlislar = IslemSerisiOlustur("Alışlar", MarkerKind.Triangle, Tema.Kar);
            serSatislar = IslemSerisiOlustur("Satışlar", MarkerKind.InvertedTriangle, Tema.Zarar);
            chartFiyat.Series.AddRange(new[] { serAlislar, serSatislar });
            chartFiyat.Series[0].ToolTipEnabled = DefaultBoolean.False;   // ipucu yalnızca işaretlerde
            chartFiyat.CrosshairEnabled = DefaultBoolean.False;
            chartFiyat.ToolTipEnabled = DefaultBoolean.True;

            // Fiyat grafiğinin altında verinin kaynağı ("Kaynak: TCMB (günlük), TCMB + simüle gün içi hareket").
            ttlKaynak = new ChartTitle
            {
                Text = "",
                Alignment = StringAlignment.Near,
                Dock = ChartTitleDockStyle.Bottom,
                Font = Yazilar.Etiket,
                TextColor = Tema.IkincilMetin,
                Indent = 12,   // başlıkla aynı sol kenar
            };
            chartFiyat.Titles.Add(ttlKaynak);

            // Portföy grafiğinin altında, değişim ihmal edilebilir düzeydeyse kısa not (bkz. AnaForm.YAraliginiAyarla).
            ttlPortfoyNotu = new ChartTitle
            {
                Text = "",
                Alignment = StringAlignment.Near,
                Dock = ChartTitleDockStyle.Bottom,
                Font = Yazilar.Etiket,
                TextColor = Tema.IkincilMetin,
                Indent = 12,
                Visibility = DefaultBoolean.False,
            };
            chartPortfoy.Titles.Add(ttlPortfoyNotu);

            bolme.Panel1.Controls.Add(chartFiyat);
            bolme.Panel2.Controls.Add(chartPortfoy);

            tabGrafik.Controls.Add(bolme);
            tabGrafik.Controls.Add(ust);
        }

        /// <summary>Yalnızca işaretlerden oluşan (çizgisiz) bir işlem serisi; ipucu metni her noktanın ToolTipHint'idir.</summary>
        private static Series IslemSerisiOlustur(string ad, MarkerKind isaret, Color renk)
        {
            var seri = new Series(ad, ViewType.Point)
            {
                ArgumentScaleType = ScaleType.DateTime,
                ValueScaleType = ScaleType.Numerical,
                ToolTipEnabled = DefaultBoolean.True,
                ToolTipPointPattern = "{HINT}",
                ShowInLegend = false,
            };
            if (seri.View is PointSeriesView nokta)
            {
                nokta.Color = renk;
                nokta.PointMarkerOptions.Kind = isaret;
                nokta.PointMarkerOptions.Size = 14;
                nokta.PointMarkerOptions.BorderColor = Tema.Zemin;   // koyu kenar: çizginin üstünde de seçilsin
            }
            return seri;
        }

        /// <summary>Tek seri içeren, zaman eksenli bir çizgi grafik (DevExpress ChartControl).</summary>
        private static ChartControl CizgiGrafigiOlustur(string baslik, Color renk)
        {
            var grafik = new ChartControl { Dock = DockStyle.Fill };
            grafik.Legend.Visibility = DefaultBoolean.False;
            grafik.BorderOptions.Color = Tema.Ayrac;   // iki grafiği ayıran ince çerçeve (paletin ayraç rengi)
            // Başlık sola hizalı, bölüm başlığı kademesinde: iki grafiğin başlığı aynı sol kenardan başlar.
            grafik.Titles.Add(new ChartTitle
            {
                Text = baslik,
                Font = Yazilar.BolumBasligi,
                TextColor = Tema.Metin,
                Alignment = StringAlignment.Near,
                Dock = ChartTitleDockStyle.Top,
                Indent = 12,
            });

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
            if (grafik.Diagram is XYDiagram diyagram)
                EksenGorunumu(diyagram);
            return grafik;
        }

        /// <summary>
        /// Eksenlerin koyu temaya uyumlu görünümü. Izgara çizgileri çok silik (ayraç rengi zemine karıştırılmış), yalnızca
        /// yatay: veriyi bastırmaz. Eksen yazıları yardımcı metin kademesinde ve soluk renkte. Renkler paletten türetilir.
        /// </summary>
        internal static void EksenGorunumu(XYDiagram diyagram)
        {
            var silik = Tema.Karistir(Tema.Zemin, Tema.Ayrac, 0.55);

            diyagram.DefaultPane.BorderVisible = false;
            diyagram.AxisY.GridLines.Visible = true;
            diyagram.AxisY.GridLines.Color = silik;
            diyagram.AxisY.GridLines.MinorVisible = false;
            diyagram.AxisX.GridLines.Visible = false;   // dikey ızgara yok: zaman etiketleri yeterli

            foreach (Axis eksen in new Axis[] { diyagram.AxisX, diyagram.AxisY })
            {
                eksen.Color = Tema.Ayrac;
                eksen.Label.Font = Yazilar.Etiket;
                eksen.Label.TextColor = Tema.IkincilMetin;
                eksen.Title.Font = Yazilar.Etiket;
                eksen.Title.TextColor = Tema.IkincilMetin;
                eksen.Tickmarks.MinorVisible = false;
            }
            diyagram.AxisY.Tickmarks.Visible = false;
        }

        /// <summary>Salt okunur, satır ekleme/silme kapalı bir grid oluşturup kapsayıcıya (sekme, diyalog) yerleştirir.</summary>
        /// <summary>Boş gridlerin altındaki eylem ipucu: kullanıcıyı ilk adıma yönlendirir.</summary>
        private const string BosDurumIpucu = "Sağdaki panelden emir vererek başlayın.";

        internal static (GridControl grid, GridView gorunum) GridOlustur(Control kap, string bosMesaj,
            string? bosIpucu = null, string? bosSimge = null)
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

            // Satırlar arasında çok hafif yatay çizgi (paletin ayraç rengi), dikey çizgi yok: sakin, tablo gibi bir görünüm.
            // Fare üzerine gelince satır skin'in kendi "üzerinde" rengiyle vurgulanır; seçili satır skin'in odak rengiyle.
            gorunum.OptionsView.ShowVerticalLines = DefaultBoolean.False;
            gorunum.OptionsView.ShowHorizontalLines = DefaultBoolean.True;
            gorunum.Appearance.HorzLine.BackColor = Tema.Ayrac;
            gorunum.Appearance.HorzLine.Options.UseBackColor = true;
            gorunum.OptionsSelection.EnableAppearanceHotTrackedRow = DefaultBoolean.True;
            gorunum.OptionsSelection.EnableAppearanceFocusedRow = true;
            gorunum.OptionsSelection.EnableAppearanceHideSelection = false;   // grid odakta değilken de seçili satır aynı kalır
            gorunum.FocusRectStyle = DrawFocusRectStyle.None;   // salt okunur grid: hücrede noktalı odak çerçevesi gereksiz
            foreach (var secili in new[] { gorunum.Appearance.FocusedRow, gorunum.Appearance.SelectedRow })
            {
                secili.BackColor = Tema.SeciliSatir;   // belirgin ama sakin (paletten türetilir, bkz. Tema.SeciliSatir)
                secili.ForeColor = Tema.Metin;
                secili.Options.UseBackColor = true;
                secili.Options.UseForeColor = true;
            }

            // Okunabilirlik (dört grid için ortak): büyük yazı, kalın başlıklar, ferah satırlar, genişliğe oturan kolonlar.
            GridOkunabilirligi.Uygula(gorunum, bosMesaj, bosIpucu, bosSimge);

            // Sembol kolonu piyasa renginde rozet olarak çizilir (ABD mavi, BIST yeşil, Döviz turuncu).
            gorunum.CustomDrawCell += (_, e) => SembolRozeti.Ciz(gorunum, e);

            kap.Controls.Add(grid);
            return (grid, gorunum);
        }

        /// <param name="siralamaAlani">
        /// Kolon metin gösteriyorsa sıralama bu ham sayı alanına göre yapılır (yoksa "1.000" &lt; "200" olurdu).
        /// Verilirse kolon sayısal kabul edilip sağa yaslanır.
        /// </param>
        internal static void KolonEkle(GridView gorunum, string alan, string baslik, int genislik,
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
