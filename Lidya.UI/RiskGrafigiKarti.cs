using System.Globalization;
using DevExpress.Utils;
using DevExpress.XtraCharts;
using Lidya.Business.Portfoy;
using Lidya.Domain.Enums;
using Lidya.UI.Sunum;

namespace Lidya.UI;

/// <summary>
/// Asistan sohbetinde "Portföyümde risk nerede yoğunlaşıyor?" sorusunun grafik kartı. İş mantığı içermez: bütün
/// yüzdeler Business katmanında (RiskDagilimiHesaplayici) hesaplanır, etiket metinleri de oradan hazır gelir
/// (AgirlikMetni). Asistanın metni aynı nesneden yazıldığı için grafik ile metin birebir aynı rakamları gösterir.
///
///   ┃ Risk dağılımı · toplam 101.000,00 TRY (nakit dahil)              koddan hesaplandı · 21:30
///   ┃ ┌ Pozisyon ağırlıkları ─────────┐ ┌ Para birimi dağılımı ─────────┐
///   ┃ │   (halka grafik)  ■ THYAO %32,7│ │ TRY ███████████████ %82,2     │
///   ┃ │                   ■ Nakit %49,5│ │ USD ████ %17,8                │
///   ┃ └───────────────────────────────┘ └───────────────────────────────┘
///   ┃ Yüzdeler toplam portföy değerine (nakit dahil) göredir. Yatırım tavsiyesi değildir.
///
/// Renkler Grafik sekmesiyle ve sembol rozetleriyle aynı kaynaktan (Tema): ABD pozisyonları mavi, BIST yeşil,
/// döviz sarı tonlarında; nakit soluk gri. Para birimi çubuklarında TRY yeşil (BIST), USD mavi (ABD), diğer dövizler sarı.
/// </summary>
public sealed class RiskGrafigiKarti : SohbetOgesi
{
    private const TextFormatFlags Bicim = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
    private const int Kenar = 14;
    private const int SeritGenisligi = 4;
    private const int GrafikYuksekligi = 260;
    private const int GrafikArasi = 10;
    // Ölçüler 96 DPI pikselidir; O() ile ekranın ölçeğine çevrilir (%125'te 1,25 kat).
    // Yan yana dizildiğinde her grafiğe ~370 px düşer: halka + sağındaki lejant ancak bu genişlikte birlikte sığar.
    // Daha dar alanda grafikler alt alta dizilir; halka tam genişliği alır.
    private const int YanYanaEnAzGenislik = 760;

    private static readonly Font BaslikYazisi = new("Segoe UI", 11.5f, FontStyle.Bold);
    private static readonly Font AltBaslikYazisi = new("Segoe UI", 9f);
    private static readonly Font UyariYazisi = new("Segoe UI", 9.5f, FontStyle.Bold);
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Kartın altındaki sabit not.</summary>
    public const string AltNot = "Yüzdeler toplam portföy değerine (nakit dahil) göredir. Bilgi amaçlıdır, yatırım tavsiyesi değildir.";

    private readonly RiskDagilimi _risk;
    private readonly Color _zemin;
    private readonly ChartControl _halka;
    private readonly ChartControl _cubuk;

    public RiskDagilimi Risk => _risk;

    public RiskGrafigiKarti(RiskDagilimi risk, Color zemin) : base(kullanicininMi: false)
    {
        _risk = risk;
        _zemin = zemin;
        _halka = HalkaGrafigiOlustur();
        _cubuk = CubukGrafigiOlustur();
        Controls.Add(_halka);
        Controls.Add(_cubuk);
    }

    private string Baslik => $"Risk dağılımı · toplam {_risk.ToplamDeger.ToString("N2", Tr)} {_risk.HesapParaBirimi} (nakit dahil)";
    private string AltBaslik => $"Bütün değerler koddan hesaplanmıştır (yapay zeka üretmez) · {_risk.HesaplanmaZamani:dd.MM.yyyy HH:mm}";

    // ================= Yerleşim =================

    /// <summary>96 DPI pikselini ekranın ölçeğine çevirir.</summary>
    private int O(int piksel) => (int)Math.Round(piksel * DeviceDpi / 96.0);

    public override Size BoyutHesapla(int enGenis) => new(enGenis, Yerlesim(enGenis).Yukseklik);

    /// <summary>Başlık, iki grafik ve alt notun konumları; ölçme, yerleştirme ve çizme aynı hesabı kullanır.</summary>
    private (Rectangle Baslik, Rectangle AltBaslik, Rectangle Halka, Rectangle Cubuk, Rectangle Not, int Yukseklik) Yerlesim(int genislik)
    {
        int sol = SeritGenisligi + Kenar;
        int ic = Math.Max(O(200), genislik - sol - Kenar);
        int y = 10;

        int Yukseklik(string metin, Font yazi) =>
            TextRenderer.MeasureText(metin, yazi, new Size(ic, int.MaxValue), Bicim).Height;

        var baslik = new Rectangle(sol, y, ic, Yukseklik(Baslik, BaslikYazisi));
        y = baslik.Bottom;
        var altBaslik = new Rectangle(sol, y, ic, Yukseklik(AltBaslik, AltBaslikYazisi));
        y = altBaslik.Bottom + 8;

        Rectangle halka, cubuk;
        int grafikH = O(GrafikYuksekligi);
        if (ic >= O(YanYanaEnAzGenislik))
        {
            int w = (ic - GrafikArasi) / 2;
            halka = new Rectangle(sol, y, w, grafikH);
            cubuk = new Rectangle(sol + w + GrafikArasi, y, ic - w - GrafikArasi, grafikH);
            y += grafikH;
        }
        else
        {
            halka = new Rectangle(sol, y, ic, grafikH);
            cubuk = new Rectangle(sol, halka.Bottom + GrafikArasi, ic, grafikH);   // tam yükseklik: beş çubuğun etiketi de sığar
            y = cubuk.Bottom;
        }

        var not = new Rectangle(sol, y + 8, ic, Yukseklik(AltNot, UyariYazisi));
        return (baslik, altBaslik, halka, cubuk, not, not.Bottom + 12);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var y = Yerlesim(Width);
        _halka.Bounds = y.Halka;
        _cubuk.Bounds = y.Cubuk;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ZeminiCiz(e.Graphics, _zemin);
        using (var serit = new SolidBrush(Tema.Vurgu))   // görünüm kartıyla aynı sol şerit
            e.Graphics.FillRectangle(serit, 0, KoseYaricapi, SeritGenisligi, Height - 2 * KoseYaricapi);

        var y = Yerlesim(Width);
        TextRenderer.DrawText(e.Graphics, Baslik, BaslikYazisi, y.Baslik, Tema.Metin, Bicim);
        TextRenderer.DrawText(e.Graphics, AltBaslik, AltBaslikYazisi, y.AltBaslik, Tema.IkincilMetin, Bicim);
        TextRenderer.DrawText(e.Graphics, AltNot, UyariYazisi, y.Not, Tema.Uyari, Bicim);
    }

    // ================= Grafikler =================

    /// <summary>Pozisyon ağırlıkları: halka grafik, her pozisyon bir dilim, nakit ayrı (gri) dilim.</summary>
    private ChartControl HalkaGrafigiOlustur()
    {
        var grafik = GrafikIskeleti("Pozisyon ağırlıkları");
        var seri = new Series("Ağırlık", ViewType.Doughnut);

        var renkler = DilimRenkleri();
        for (int i = 0; i < _risk.Pozisyonlar.Count; i++)
        {
            var p = _risk.Pozisyonlar[i];
            seri.Points.Add(new SeriesPoint(p.Sembol, (double)p.Agirlik) { Color = renkler[i], Tag = p.AgirlikMetni });
        }
        if (_risk.Nakit > 0 || _risk.Pozisyonlar.Count == 0)
            seri.Points.Add(new SeriesPoint(RiskDagilimi.NakitAdi, (double)_risk.NakitAgirligi)
                { Color = NakitRengi, Tag = _risk.NakitAgirligiMetni });

        if (seri.View is DoughnutSeriesView halka)
        {
            halka.HoleRadiusPercent = 58;
            halka.Border.Color = _zemin;   // dilimler arasında zemin renginde ince ayraç
        }
        // Dilim üstünde yazı yok: koyu tonlu dilimlerde okunmaz, dar dilimlere sığmaz. Kesin değer lejantta.
        seri.LabelsVisibility = DefaultBoolean.False;
        grafik.Series.Add(seri);

        // Lejant: "THYAO  %32,7" — yüzde metni Business katmanından hazır gelir (asistanın metniyle aynı biçim).
        // RightOutside: lejant halkanın DIŞINDA, sağında durur; halka kalan alana küçülür, ikisi üst üste binmez.
        grafik.Legend.Visibility = DefaultBoolean.True;
        grafik.Legend.AlignmentHorizontal = LegendAlignmentHorizontal.RightOutside;
        grafik.Legend.AlignmentVertical = LegendAlignmentVertical.Center;
        grafik.Legend.BackColor = _zemin;
        grafik.Legend.Border.Visibility = DefaultBoolean.False;
        grafik.Legend.TextColor = Tema.Metin;
        grafik.Legend.Font = Yazilar.Govde;

        grafik.CustomDrawSeriesPoint += (_, e) => e.LegendText = $"{e.SeriesPoint.Argument}  {e.SeriesPoint.Tag as string}";
        return grafik;
    }

    /// <summary>Para birimi dağılımı: yatay çubuklar (büyükten küçüğe), eksen %0–100.</summary>
    private ChartControl CubukGrafigiOlustur()
    {
        var grafik = GrafikIskeleti("Para birimi dağılımı");
        var seri = new Series("Para birimi", ViewType.Bar) { ArgumentScaleType = ScaleType.Qualitative };

        // Çubuklar yukarıdan aşağıya büyükten küçüğe okunsun diye ters eklenir (döndürülmüş eksen alttan başlar).
        foreach (var b in _risk.ParaBirimleri.Reverse())
            seri.Points.Add(new SeriesPoint(b.ParaBirimi.ToString(), (double)b.Agirlik) { Color = BirimRengi(b.ParaBirimi), Tag = b.AgirlikMetni });

        if (seri.View is BarSeriesView cubuk)
        {
            cubuk.BarWidth = 0.55;
            cubuk.FillStyle.FillMode = FillMode.Solid;
            cubuk.Border.Visibility = DefaultBoolean.False;
        }
        seri.LabelsVisibility = DefaultBoolean.True;
        if (seri.Label is BarSeriesLabel etiket)
        {
            etiket.Position = BarSeriesLabelPosition.Top;
            EtiketGorunumu(etiket, Tema.Metin);
        }
        grafik.Series.Add(seri);
        grafik.CustomDrawSeriesPoint += (_, e) => e.LabelText = e.SeriesPoint.Tag as string ?? "";

        if (grafik.Diagram is XYDiagram diyagram)
        {
            AnaForm.EksenGorunumu(diyagram);   // Grafik sekmesiyle aynı eksen ve ızgara görünümü
            diyagram.Rotated = true;
            diyagram.DefaultPane.BackColor = _zemin;
            diyagram.AxisY.WholeRange.SetMinMaxValues(0, 100);
            diyagram.AxisY.VisualRange.SetMinMaxValues(0, 100);
            diyagram.AxisY.WholeRange.SideMarginsValue = 0;
            diyagram.AxisY.NumericScaleOptions.AutoGrid = false;
            diyagram.AxisY.NumericScaleOptions.GridSpacing = 25;
            diyagram.AxisY.Label.TextPattern = "%{V:0}";
            diyagram.AxisX.Label.Font = Yazilar.Govde;
            diyagram.AxisX.Label.TextColor = Tema.Metin;
        }
        return grafik;
    }

    /// <summary>Grafik sekmesindeki grafiklerle aynı iskelet: sola yaslı başlık, lejant yok, kart zemininde.</summary>
    private ChartControl GrafikIskeleti(string baslik)
    {
        var grafik = new ChartControl
        {
            BackColor = _zemin,
            CrosshairEnabled = DefaultBoolean.False,
            ToolTipEnabled = DefaultBoolean.False,
            RuntimeHitTesting = false,
        };
        grafik.BorderOptions.Color = Tema.Ayrac;
        grafik.Legend.Visibility = DefaultBoolean.False;
        grafik.Titles.Add(new ChartTitle
        {
            Text = baslik,
            Font = Yazilar.BolumBasligi,
            TextColor = Tema.Metin,
            Alignment = StringAlignment.Near,
            Dock = ChartTitleDockStyle.Top,
            Indent = 12,
        });
        return grafik;
    }

    private void EtiketGorunumu(SeriesLabelBase etiket, Color yazi)
    {
        etiket.Font = Yazilar.Govde;
        etiket.TextColor = yazi;
        etiket.BackColor = Color.Transparent;
        etiket.Border.Visibility = DefaultBoolean.False;
        etiket.LineVisibility = DefaultBoolean.False;
        etiket.EnableAntialiasing = DefaultBoolean.True;
    }

    // ================= Renkler =================

    private static Color NakitRengi => Tema.Karistir(Tema.IkincilMetin, Tema.Zemin, 0.35);

    private static Color BirimRengi(ParaBirimi birim) => birim switch
    {
        ParaBirimi.TRY => Tema.RozetBIST,
        ParaBirimi.USD => Tema.RozetABD,
        // Diğer dövizler (döviz çiftlerinden gelir) sarı tonlarında; her biri bir ton farklı.
        ParaBirimi.EUR => Tema.RozetDoviz,
        ParaBirimi.GBP => Tema.Karistir(Tema.RozetDoviz, Tema.Zemin, 0.30),
        ParaBirimi.CHF => Tema.Karistir(Tema.RozetDoviz, Color.White, 0.35),
        _ => Tema.Karistir(Tema.RozetDoviz, Tema.Zemin, 0.55),
    };

    /// <summary>
    /// Her pozisyonun dilim rengi: piyasasının rozet rengi (ABD mavi, BIST yeşil, Döviz sarı), aynı piyasadaki her yeni
    /// pozisyonda bir ton farklı (açık/koyu sırayla). Böylece bitişik iki dilim aynı renkte olmaz, piyasa yine okunur.
    /// </summary>
    private List<Color> DilimRenkleri()
    {
        double[] tonlar = [0, 0.30, -0.35, 0.55, -0.6];   // pozitif: zemine doğru koyulaş, negatif: beyaza doğru açıl
        var sayac = new Dictionary<Piyasa, int>();
        var renkler = new List<Color>();
        foreach (var p in _risk.Pozisyonlar)
        {
            int sira = sayac.GetValueOrDefault(p.Piyasa);
            sayac[p.Piyasa] = sira + 1;
            Color temel = SembolRozeti.Renk(p.Piyasa);
            double ton = tonlar[sira % tonlar.Length];
            renkler.Add(ton >= 0 ? Tema.Karistir(temel, Tema.Zemin, ton) : Tema.Karistir(temel, Color.White, -ton));
        }
        return renkler;
    }
}
