using DevExpress.XtraEditors;
using Lidya.Business.YapayZeka;
using Lidya.UI.Sunum;

namespace Lidya.UI;

/// <summary>
/// Asistanın doğal dille verilen emirden hazırladığı TASLAK: sohbet balonundan ayrı, onay düğmeli bir kart.
/// İş mantığı içermez; metin ve sayılar Business katmanından (DogalDilEmirServisi) gelir.
///
///   ┃ Emir taslağı · onay bekliyor                                   LimitEmri
///   ┃ AAPL için limit alış emri: 5 adet, 340,00 USD. Tahmini maliyet 68.068,00 TRY (komisyon dahil). ...
///   ┃ Emir henüz verilmedi. Onaylarsan yalnızca sağdaki emir formu doldurulur.
///   ┃ [Onayla, formu doldur]  [Vazgeç]
///
/// "Onayla" emri KAYDETMEZ: yalnızca formu doldurur; emri kullanıcı "Emir ver" düğmesiyle kendisi verir.
/// Onaydan sonra durum satırı kullanıcıyı yönlendirir ("Emir ver"e bas). AnaForm emir verilince
/// <see cref="EmirVerildi"/>, yerine yeni bir taslak onaylanınca <see cref="YenisiOnaylandi"/> çağırır.
/// </summary>
public sealed class EmirTaslagiKarti : SohbetOgesi
{
    private const TextFormatFlags Bicim = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
    private const int Kenar = 14;
    private const int SeritGenisligi = 4;
    private const int Aralik = 8;
    private const int DugmeYuksekligi = 34;

    private static readonly Font BaslikYazisi = new("Segoe UI", 11.5f, FontStyle.Bold);
    private static readonly Font SinifYazisi = new("Segoe UI", 9f);
    private static readonly Font MetinYazisi = new("Segoe UI", 11f);
    private static readonly Font DurumYazisi = new("Segoe UI", 9.5f, FontStyle.Italic);

    private readonly EmirTaslagiSonucu _sonuc;
    private readonly Action<EmirTaslagiKarti> _formaAktar;
    private readonly Color _zemin;
    private readonly SimpleButton _btnOnayla;
    private readonly SimpleButton _btnVazgec;
    private string _durum = "Emir henüz verilmedi. Onaylarsan yalnızca sağdaki emir formu doldurulur.";
    private Color _durumRengi = Tema.IkincilMetin;

    /// <summary>Onaydan sonra kartta ve durum çubuğunda görünen yönlendirme metni.</summary>
    public const string FormDolduMetni = "Emir formu dolduruldu. Vermek için sağdaki 'Emir ver' düğmesine bas.";

    /// <param name="formaAktar">
    /// Onaylanınca çağrılır: taslağı emir formuna yazar (AnaForm). Emir kaydetmez. Kartın kendisi verilir ki
    /// AnaForm emir verildiğinde ya da yeni taslak geldiğinde bu kartın durum satırını güncelleyebilsin.
    /// </param>
    public EmirTaslagiKarti(EmirTaslagiSonucu sonuc, Action<EmirTaslagiKarti> formaAktar, Color zemin) : base(kullanicininMi: false)
    {
        if (sonuc.Taslak is null)
            throw new ArgumentException("Kart yalnızca onay bekleyen bir taslakla oluşturulur.", nameof(sonuc));
        _sonuc = sonuc;
        _formaAktar = formaAktar;
        _zemin = zemin;

        _btnOnayla = new SimpleButton { Text = "Onayla, formu doldur", Height = DugmeYuksekligi, Width = 190 };
        _btnOnayla.Appearance.Font = Yazilar.BirincilDugme;
        _btnOnayla.Appearance.BackColor = DevExpress.LookAndFeel.DXSkinColors.FillColors.Primary;
        _btnOnayla.Appearance.Options.UseBackColor = true;
        _btnOnayla.Click += (_, _) => Onayla();

        _btnVazgec = new SimpleButton { Text = "Vazgeç", Height = DugmeYuksekligi, Width = 100 };
        _btnVazgec.Appearance.Font = Yazilar.Govde;
        _btnVazgec.Click += (_, _) => Kapat("Vazgeçildi; emir verilmedi.", Tema.IkincilMetin);

        Controls.Add(_btnOnayla);
        Controls.Add(_btnVazgec);
    }

    public EmirTaslagi Taslak => _sonuc.Taslak!;

    /// <summary>Taslağın tamamı (hangi simülasyonda hazırlandığı dahil); AnaForm forma aktarmadan önce doğrular.</summary>
    public EmirTaslagiSonucu Sonuc => _sonuc;

    /// <summary>Taslak forma aktarılamadı (ör. başka bir simülasyonda hazırlanmış): kart nedenini söyler.</summary>
    public void Aktarilamadi(string neden) => Kapat(neden, Tema.Zarar);

    private void Onayla()
    {
        Kapat(FormDolduMetni, Tema.Uyari);
        _formaAktar(this);
    }

    /// <summary>Formdaki bu taslakla emir verildi: kart sonucu gösterir.</summary>
    public void EmirVerildi(int emirNo) => Kapat($"✓ Emir verildi (No {emirNo}). Emirler sekmesinden izleyebilirsin.", Tema.Kar);

    /// <summary>Bu taslak verilmeden yeni bir taslak forma aktarıldı: eski kart artık geçerli değil.</summary>
    public void YenisiOnaylandi() => Kapat("Bu taslağın yerine yeni taslak forma aktarıldı; bu emir verilmedi.", Tema.IkincilMetin);

    /// <summary>Kart bir kez kullanılır: düğmeler kapanır, durum satırı sonucu söyler (yükseklik değişmez).</summary>
    private void Kapat(string durum, Color renk)
    {
        _btnOnayla.Enabled = false;
        _btnVazgec.Enabled = false;
        _durum = durum;
        _durumRengi = renk;
        Invalidate();
    }

    public override Size BoyutHesapla(int enGenis)
    {
        var y = Yerlesim(enGenis);
        return new Size(enGenis, y.Toplam);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var y = Yerlesim(Width);
        _btnOnayla.Location = new Point(Kenar + SeritGenisligi, y.DugmeY);
        _btnVazgec.Location = new Point(_btnOnayla.Right + Aralik, y.DugmeY);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ZeminiCiz(e.Graphics, _zemin);
        using (var serit = new SolidBrush(Tema.Uyari))   // görünüm kartından farklı renk: bu bir eylem taslağı
            e.Graphics.FillRectangle(serit, 0, KoseYaricapi, SeritGenisligi, Height - 2 * KoseYaricapi);

        var y = Yerlesim(Width);
        TextRenderer.DrawText(e.Graphics, "Emir taslağı · onay bekliyor", BaslikYazisi, y.Baslik, Tema.Metin, Bicim);
        TextRenderer.DrawText(e.Graphics, _sonuc.EmirSinifi ?? "", SinifYazisi, y.Sinif, Tema.IkincilMetin,
            Bicim | TextFormatFlags.Right);
        TextRenderer.DrawText(e.Graphics, _sonuc.Metin, MetinYazisi, y.Metin, Tema.Metin, Bicim);
        TextRenderer.DrawText(e.Graphics, _durum, DurumYazisi, y.Durum, _durumRengi, Bicim);
    }

    private readonly record struct Bolumler(Rectangle Baslik, Rectangle Sinif, Rectangle Metin, Rectangle Durum, int DugmeY, int Toplam);

    /// <summary>Ölçme ve çizme aynı hesabı kullanır; durum satırı iki satırlık yer ayırır (metni değişince kart büyümez).</summary>
    private Bolumler Yerlesim(int genislik)
    {
        int sol = Kenar + SeritGenisligi;
        int icGenislik = Math.Max(100, genislik - sol - Kenar);
        int y = Kenar;

        int baslikH = TextRenderer.MeasureText("Ag", BaslikYazisi).Height;
        var baslik = new Rectangle(sol, y, icGenislik, baslikH);
        var sinif = new Rectangle(sol, y + 3, icGenislik, baslikH);
        y += baslikH + Aralik;

        int metinH = TextRenderer.MeasureText(_sonuc.Metin, MetinYazisi, new Size(icGenislik, int.MaxValue), Bicim).Height;
        var metin = new Rectangle(sol, y, icGenislik, metinH);
        y += metinH + Aralik;

        int durumH = TextRenderer.MeasureText("Ag\nAg", DurumYazisi, new Size(icGenislik, int.MaxValue), Bicim).Height;
        var durum = new Rectangle(sol, y, icGenislik, durumH);
        y += durumH + Aralik;

        int dugmeY = y;
        y += DugmeYuksekligi + Kenar;
        return new Bolumler(baslik, sinif, metin, durum, dugmeY, y);
    }
}
