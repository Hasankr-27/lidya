using DevExpress.LookAndFeel;
using DevExpress.Skins;

namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Uygulamanın teması: DevExpress "The Bezier" vektör skin'i + "Blue Velvet"ten türetilen palet (koyu lacivert zemin,
/// açık gri-mavi metin, tek mavi vurgu). Zemin ve metin renklerini skin çizer; elle boyama yapılmaz.
///
/// Uygulamanın kendi anlam renkleri (kâr, zarar, uyarı, ikincil metin, rozetler) de paletin KENDİ
/// renklerinden alınır. Her biri koyu zeminde okunur mu diye WCAG kontrast oranıyla ölçülür;
/// yetmezse beyaza doğru açılarak hedef orana getirilir. Böylece hiçbir metin zemine karışmaz.
/// </summary>
public static class Tema
{
    public const string SkinAdi = "The Bezier";
    public const string PaletAdi = "Blue Velvet";

    // Kontrast hedefleri (WCAG: normal metin için en az 4,5:1).
    private const double KarZararHedefi = 6.0;   // kâr/zarar rakamları belirgin olsun
    private const double UyariHedefi = 7.0;      // alt çubuktaki uyarı çok net okunsun
    private const double MetinHedefi = 4.5;      // ikincil (başlık, kaynak) metinler

    /// <summary>Zemin renkleri: panel zemini ve grid satır zemini (kontrast ikisine karşı da ölçülür).</summary>
    public static Color Zemin { get; private set; } = Color.FromArgb(28, 50, 74);
    private static Color _satirZemini = Color.FromArgb(31, 54, 80);

    /// <summary>
    /// Kart yüzeyi (KPI kartları, seçili varlık kartı): zeminden bir kademe açık. Paletin "Paint Shadow" ve
    /// "Paint Deep Shadow" tonlarının arasıdır; paletten türetilir, elle seçilmiş bir renk değildir.
    /// </summary>
    public static Color KartZemini { get; private set; } = Color.FromArgb(36, 60, 87);

    /// <summary>İnce kenarlık ve ayraç çizgileri (paletin "Paint Deep Shadow" rengi).</summary>
    public static Color Ayrac { get; private set; } = Color.FromArgb(45, 70, 100);

    /// <summary>
    /// Grid'de seçili satır: paletin vurgu rengi ("Accent Paint") satır zeminine %25 karıştırılmış hali. Skin'in tam doygun
    /// vurgu mavisi tabloda fazla bağırıyor; bu ton belirgin ama sakin kalır, üstündeki metin ve renkli rakamlar okunur.
    /// </summary>
    public static Color SeciliSatir { get; private set; } = Color.FromArgb(28, 81, 122);

    /// <summary>Ana metin rengi (paletin "Brush" rengi).</summary>
    public static Color Metin { get; private set; } = Color.FromArgb(201, 220, 242);

    public static Color Kar { get; private set; } = Color.LightGreen;
    public static Color Zarar { get; private set; } = Color.LightCoral;
    public static Color Uyari { get; private set; } = Color.Gold;
    public static Color IkincilMetin { get; private set; } = Color.LightGray;
    public static Color Vurgu { get; private set; } = Color.DeepSkyBlue;

    /// <summary>Sembol rozetleri: açık dolgu üzerine koyu (zemin renginde) yazı.</summary>
    public static Color RozetABD { get; private set; } = Color.CornflowerBlue;
    public static Color RozetBIST { get; private set; } = Color.MediumSeaGreen;
    public static Color RozetDoviz { get; private set; } = Color.Goldenrod;
    public static Color RozetYazisi => Zemin;

    /// <summary>Program.Main'de, ilk form açılmadan önce bir kez çağrılır.</summary>
    public static void Uygula()
    {
        SkinManager.EnableFormSkins();   // pencere başlık çubuğu da skin'e uysun
        // Gövde yazı kademesi tüm DevExpress kontrollerinin varsayılanı: ayrıca yazı verilmeyen her şey aynı boyda.
        DevExpress.XtraEditors.WindowsFormsSettings.DefaultFont = Yazilar.Govde;
        UserLookAndFeel.Default.SetSkinStyle(SkinStyle.Bezier, SkinSvgPalette.Bezier.BlueVelvet);
        TuretilmisPaletiUygula();
        RenkleriPalettenAl();
    }

    /// <summary>Blue Velvet'ten türetilen paletin adı.</summary>
    public const string TuretilmisPaletAdi = "PortfolioSim Lacivert";

    /// <summary>
    /// Blue Velvet'in kopyası, tek farkla: "Key Paint" (başlık çubuğu ve form kenarlığı) parlak mavi yerine paletin kendi
    /// koyu yüzey tonu ("Paint Deep Shadow"), "Key Brush" (başlık yazısı) paletin metin rengi. Böylece pencere çerçevesi
    /// uygulamanın lacivert yüzeyine karışır; Windows'un/skin'in parlak mavi başlık çubuğu kalmaz. Yeni renk uydurulmaz:
    /// iki renk de paletin kendisinden alınır. Vurgu rengi (seçimler, birincil düğme) aynı kalır.
    /// </summary>
    private static void TuretilmisPaletiUygula()
    {
        var skin = CommonSkins.GetSkin(UserLookAndFeel.Default);
        var kaynak = skin.CustomSvgPalettes
            .FirstOrDefault(p => p.Key.Name == UserLookAndFeel.Default.ActiveSvgPaletteName).Value;
        if (kaynak is null || kaynak["Key Paint"] is null || kaynak["Paint Deep Shadow"] is null || kaynak["Brush"] is null)
            return;   // beklenen renkler yoksa Blue Velvet olduğu gibi kalır

        var palet = new DevExpress.Utils.Svg.SvgPalette();
        foreach (var renk in kaynak.Colors)
            palet.Colors.Add(new DevExpress.Utils.Svg.SvgColor(renk.Name, renk.Value));
        palet["Key Paint"].Value = kaynak["Paint Deep Shadow"].Value;
        palet["Key Brush"].Value = kaynak["Brush"].Value;
        if (palet["Key Brush Light"] is { } acik)
            acik.Value = kaynak["Brush"].Value;

        if (!skin.CustomSvgPalettes.Keys.Any(k => k.Name == TuretilmisPaletAdi))
            skin.CustomSvgPalettes.Add(new DevExpress.Utils.Svg.SvgPaletteKey(skin.CustomSvgPalettes.Count, TuretilmisPaletAdi), palet);
        UserLookAndFeel.Default.SetSkinStyle(SkinAdi, TuretilmisPaletAdi);
    }

    /// <summary>Aktif paletin renklerini okuyup anlam renklerini hesaplar.</summary>
    private static void RenkleriPalettenAl()
    {
        var skin = CommonSkins.GetSkin(UserLookAndFeel.Default);
        var palet = skin.CustomSvgPalettes
            .FirstOrDefault(p => p.Key.Name == UserLookAndFeel.Default.ActiveSvgPaletteName).Value;
        if (palet is null)
            return;   // palet bulunamazsa yukarıdaki güvenli varsayılanlar kalır

        Color Al(string ad, Color yedek) => palet[ad]?.Value ?? yedek;

        Zemin = Al("Paint", Zemin);
        _satirZemini = Al("White", _satirZemini);   // Bezier'de "White" koyu paletlerde açık zemin tonudur
        Ayrac = Al("Paint Deep Shadow", Ayrac);
        KartZemini = Karistir(Al("Paint Shadow", KartZemini), Ayrac, 0.35);
        SeciliSatir = Karistir(_satirZemini, Al("Accent Paint", SeciliSatir), 0.25);
        Metin = Al("Brush", Metin);
        Vurgu = Okunur(Al("Accent Paint", Vurgu), MetinHedefi);

        Kar = Okunur(Al("Green", Kar), KarZararHedefi);
        Zarar = Okunur(Al("Red", Zarar), KarZararHedefi);
        Uyari = Okunur(Al("Yellow", Uyari), UyariHedefi);

        // İkincil metin: ana metnin biraz sönük hali, ama yine de okunur.
        IkincilMetin = Okunur(Karistir(Metin, Zemin, 0.3), MetinHedefi);

        // Rozetler: paletin mavi/yeşil/sarı tonları; yazı koyu olduğundan dolgu açık olmalı.
        RozetABD = Okunur(Al("Blue", RozetABD), MetinHedefi);
        RozetBIST = Okunur(Al("Green", RozetBIST), MetinHedefi);
        RozetDoviz = Okunur(Al("Yellow", RozetDoviz), MetinHedefi);
    }

    // ================= Renk yardımcıları =================

    /// <summary>
    /// Rengi, üç zemine (panel, grid satırı, kart) karşı da en az <paramref name="hedef"/> kontrast verene kadar beyaza doğru açar.
    /// Zaten yeterliyse rengi değiştirmez.
    /// </summary>
    public static Color Okunur(Color renk, double hedef)
    {
        for (double oran = 0; oran <= 1.0; oran += 0.05)
        {
            var aday = Karistir(renk, Color.White, oran);
            if (Kontrast(aday, Zemin) >= hedef && Kontrast(aday, _satirZemini) >= hedef && Kontrast(aday, KartZemini) >= hedef)
                return aday;
        }
        return Color.White;
    }

    /// <summary>WCAG kontrast oranı: 1 (aynı renk) ile 21 (siyah-beyaz) arası.</summary>
    public static double Kontrast(Color a, Color b)
    {
        double la = Parlaklik(a), lb = Parlaklik(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>WCAG göreli parlaklık (0 siyah, 1 beyaz).</summary>
    private static double Parlaklik(Color c)
    {
        static double Kanal(int v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Kanal(c.R) + 0.7152 * Kanal(c.G) + 0.0722 * Kanal(c.B);
    }

    /// <summary>oran = 0 → a, oran = 1 → b.</summary>
    public static Color Karistir(Color a, Color b, double oran) => Color.FromArgb(
        (int)Math.Round(a.R + (b.R - a.R) * oran),
        (int)Math.Round(a.G + (b.G - a.G) * oran),
        (int)Math.Round(a.B + (b.B - a.B) * oran));
}
