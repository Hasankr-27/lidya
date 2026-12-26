using DevExpress.XtraEditors;
using Lidya.Business.YapayZeka;
using Lidya.UI.Sunum;

namespace Lidya.UI;

/// <summary>
/// Asistanın iptal isteğinden ("THYAO emrimi iptal et") hazırladığı İPTAL TASLAĞI: eşleşen bekleyen emirleri listeler.
/// İş mantığı içermez; metin ve liste Business katmanından (EmirIptalServisi) gelir.
///
///   ┃ Emir iptali · onay bekliyor                                    2 emir
///   ┃ Bu 2 bekleyen emir isteğine uyuyor. Emri ben iptal etmedim; ...
///   ┃   • No 12 · THYAO · limit alış · 10 adet @ 280,00 TRY
///   ┃   • No 15 · THYAO · stop satış · 5 adet @ 250,00 TRY
///   ┃ Henüz hiçbir emir iptal edilmedi.
///   ┃ [İptal et]  [Vazgeç]
///
/// Emirler yalnızca kullanıcı "İptal et"e basınca iptal edilir (AnaForm → EmirIptalTaslagi.Uygula). Kart bir kez kullanılır.
/// </summary>
public sealed class EmirIptalKarti : SohbetOgesi
{
    private const TextFormatFlags Bicim = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
    private const int Kenar = 14;
    private const int SeritGenisligi = 4;
    private const int Aralik = 8;
    private const int DugmeYuksekligi = 34;

    private static readonly Font BaslikYazisi = new("Segoe UI", 11.5f, FontStyle.Bold);
    private static readonly Font SinifYazisi = new("Segoe UI", 9f);
    private static readonly Font MetinYazisi = new("Segoe UI", 11f);
    private static readonly Font ListeYazisi = new("Segoe UI", 10.5f);
    private static readonly Font DurumYazisi = new("Segoe UI", 9.5f, FontStyle.Italic);

    private readonly Func<EmirIptalKarti, Task> _iptalEt;
    private readonly Color _zemin;
    private readonly SimpleButton _btnIptalEt;
    private readonly SimpleButton _btnVazgec;
    private readonly string _liste;
    private string _durum = "Henüz hiçbir emir iptal edilmedi.";
    private Color _durumRengi = Tema.IkincilMetin;

    /// <param name="iptalEt">"İptal et"e basılınca çağrılır (AnaForm): simülasyonu doğrular, emirleri iptal eder, sonucu karta yazar.</param>
    public EmirIptalKarti(EmirIptalTaslagi taslak, Func<EmirIptalKarti, Task> iptalEt, Color zemin) : base(kullanicininMi: false)
    {
        if (!taslak.OnayBekliyor)
            throw new ArgumentException("Kart yalnızca iptal edilecek emir varken oluşturulur.", nameof(taslak));
        Taslak = taslak;
        _iptalEt = iptalEt;
        _zemin = zemin;
        _liste = string.Join("\n", taslak.Emirler.Select(e => "•  " + e.Aciklama));

        _btnIptalEt = new SimpleButton { Text = taslak.Emirler.Count == 1 ? "İptal et" : $"İptal et ({taslak.Emirler.Count} emir)", Height = DugmeYuksekligi, Width = 170 };
        _btnIptalEt.Appearance.Font = Yazilar.BirincilDugme;
        _btnIptalEt.Appearance.BackColor = DevExpress.LookAndFeel.DXSkinColors.FillColors.Danger;
        _btnIptalEt.Appearance.Options.UseBackColor = true;
        _btnIptalEt.Click += async (_, _) =>
        {
            Kapat("İptal ediliyor…", Tema.IkincilMetin);
            await _iptalEt(this);
        };

        _btnVazgec = new SimpleButton { Text = "Vazgeç", Height = DugmeYuksekligi, Width = 100 };
        _btnVazgec.Appearance.Font = Yazilar.Govde;
        _btnVazgec.Click += (_, _) => Kapat("Vazgeçildi; hiçbir emir iptal edilmedi.", Tema.IkincilMetin);

        Controls.Add(_btnIptalEt);
        Controls.Add(_btnVazgec);
    }

    public EmirIptalTaslagi Taslak { get; }

    /// <summary>İşlem bitti: kart sonucu (iptal edilenler ve edilemeyenlerin nedeni) gösterir.</summary>
    public void Sonuclandi(string metin, bool basarili) => Kapat(metin, basarili ? Tema.Kar : Tema.Zarar);

    /// <summary>Kart bir kez kullanılır: düğmeler kapanır, durum satırı sonucu söyler.</summary>
    private void Kapat(string durum, Color renk)
    {
        _btnIptalEt.Enabled = false;
        _btnVazgec.Enabled = false;
        _durum = durum;
        _durumRengi = renk;
        Invalidate();
    }

    public override Size BoyutHesapla(int enGenis) => new(enGenis, Yerlesim(enGenis).Toplam);

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var y = Yerlesim(Width);
        _btnIptalEt.Location = new Point(Kenar + SeritGenisligi, y.DugmeY);
        _btnVazgec.Location = new Point(_btnIptalEt.Right + Aralik, y.DugmeY);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ZeminiCiz(e.Graphics, _zemin);
        using (var serit = new SolidBrush(Tema.Zarar))   // taslak kartından farklı renk: bu bir iptal eylemi
            e.Graphics.FillRectangle(serit, 0, KoseYaricapi, SeritGenisligi, Height - 2 * KoseYaricapi);

        var y = Yerlesim(Width);
        TextRenderer.DrawText(e.Graphics, "Emir iptali · onay bekliyor", BaslikYazisi, y.Baslik, Tema.Metin, Bicim);
        TextRenderer.DrawText(e.Graphics, $"{Taslak.Emirler.Count} emir", SinifYazisi, y.Sinif, Tema.IkincilMetin, Bicim | TextFormatFlags.Right);
        TextRenderer.DrawText(e.Graphics, Taslak.Metin, MetinYazisi, y.Metin, Tema.Metin, Bicim);
        TextRenderer.DrawText(e.Graphics, _liste, ListeYazisi, y.Liste, Tema.Metin, Bicim);
        TextRenderer.DrawText(e.Graphics, _durum, DurumYazisi, y.Durum, _durumRengi, Bicim);
    }

    private readonly record struct Bolumler(Rectangle Baslik, Rectangle Sinif, Rectangle Metin, Rectangle Liste, Rectangle Durum, int DugmeY, int Toplam);

    /// <summary>Ölçme ve çizme aynı hesabı kullanır; durum satırı üç satırlık yer ayırır (sonuç metni uzun olabilir).</summary>
    private Bolumler Yerlesim(int genislik)
    {
        int sol = Kenar + SeritGenisligi;
        int icGenislik = Math.Max(100, genislik - sol - Kenar);
        int y = Kenar;

        int baslikH = TextRenderer.MeasureText("Ag", BaslikYazisi).Height;
        var baslik = new Rectangle(sol, y, icGenislik, baslikH);
        var sinif = new Rectangle(sol, y + 3, icGenislik, baslikH);
        y += baslikH + Aralik;

        int metinH = TextRenderer.MeasureText(Taslak.Metin, MetinYazisi, new Size(icGenislik, int.MaxValue), Bicim).Height;
        var metin = new Rectangle(sol, y, icGenislik, metinH);
        y += metinH + Aralik;

        int listeGenislik = icGenislik - 12;
        int listeH = TextRenderer.MeasureText(_liste, ListeYazisi, new Size(listeGenislik, int.MaxValue), Bicim).Height;
        var liste = new Rectangle(sol + 12, y, listeGenislik, listeH);
        y += listeH + Aralik;

        int durumH = TextRenderer.MeasureText("Ag\nAg\nAg", DurumYazisi, new Size(icGenislik, int.MaxValue), Bicim).Height;
        var durum = new Rectangle(sol, y, icGenislik, durumH);
        y += durumH + Aralik;

        int dugmeY = y;
        y += DugmeYuksekligi + Kenar;
        return new Bolumler(baslik, sinif, metin, liste, durum, dugmeY, y);
    }
}
