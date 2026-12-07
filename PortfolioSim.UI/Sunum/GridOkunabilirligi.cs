using System.Runtime.CompilerServices;
using DevExpress.Images;
using DevExpress.Utils;
using DevExpress.Utils.Drawing;
using DevExpress.Utils.Svg;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraGrid.Views.Grid.ViewInfo;

namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Dört grid'in (Portföy, Emirler, Yatırımlarım, Varlıklar) ortak okunabilirlik ve yerleşim ayarları tek yerde:
///   - yazı kademeleri Yazilar sınıfından (kolon başlığı yarı kalın, hücre bir kademe büyük);
///   - kolonlar grid genişliğine yayılır (sığmıyorsa yatay kaydırma, yazı kesilmez);
///   - satırlar mevcut yüksekliğe yayılır (<see cref="EnAzSatirYuksekligi"/>–<see cref="EnFazlaSatirYuksekligi"/> piksel);
///   - satırlar üst sınıra dayanıp hâlâ yer kalıyorsa grid'in altındaki özet şeridi görünür;
///   - hiç satır yokken ortada açıklayıcı bir mesaj yazar.
/// </summary>
public static class GridOkunabilirligi
{
    private static readonly Font HucreYazisi = Yazilar.GridHucresi;
    private static readonly Font BaslikYazisi = Yazilar.KolonBasligi;
    private static readonly Font BosMesajYazisi = Yazilar.BosDurum;

    public const int EnAzSatirYuksekligi = 38;
    public const int EnFazlaSatirYuksekligi = 60;
    public const int BaslikYuksekligi = 42;

    /// <summary>
    /// Özet şeridi, şerit açıkken satırlar en az bu yükseklikte kalabiliyorsa görünür. 60 px (üst sınır) şartı
    /// 15 satırlık Varlıklar listesinde ~1000 px'lik grid isterdi ve şerit normal ekranda hiç görünmezdi.
    /// </summary>
    public const int SeritIcinSatirYuksekligi = 44;

    /// <summary>Best-fit genişliğine eklenen küçük pay (piksel); sayılar kenara yapışmasın.</summary>
    private const int HucrePayi = 8;

    /// <summary>Başlık yazısının iki yanındaki boşluk + sıralama oku için pay (piksel).</summary>
    private const int BaslikPayi = 30;

    /// <summary>Sembol rozeti yazının etrafına çerçeve çizdiği için ek pay (piksel).</summary>
    private const int RozetPayi = 18;

    /// <summary>Her grid'in yerleşim durumu (grid'e eklenmiş gibi; grid yok olunca kendiliğinden silinir).</summary>
    private static readonly ConditionalWeakTable<GridView, GridDurumu> Durumlar = new();

    private sealed class GridDurumu
    {
        public int SatirSayisi { get; set; } = -1;
        public bool KolonOlcumuBekliyor { get; set; } = true;
        public bool Yerlesiyor { get; set; }
        public string BosMesaj { get; set; } = "";
        public string? BosIpucu { get; set; }
        public SvgImage? BosSimge { get; set; }
        public Control? OzetSeridi { get; set; }
    }

    /// <summary>Grid oluşturulurken bir kez çağrılır.</summary>
    /// <param name="bosMesaj">Hiç satır yokken grid'in ortasında yazacak açıklama.</param>
    /// <param name="ipucu">Mesajın altında kullanıcıyı eyleme yönlendiren kısa ipucu (yoksa null).</param>
    /// <param name="simge">Mesajın üstündeki küçük simge: DevExpress simge kütüphanesinden SVG yolu (yoksa null).</param>
    public static void Uygula(GridView gorunum, string bosMesaj, string? ipucu = null, string? simge = null)
    {
        gorunum.Appearance.Row.Font = HucreYazisi;
        gorunum.Appearance.Row.Options.UseFont = true;
        gorunum.Appearance.HeaderPanel.Font = BaslikYazisi;
        gorunum.Appearance.HeaderPanel.Options.UseFont = true;
        gorunum.Appearance.HeaderPanel.TextOptions.VAlignment = VertAlignment.Center;
        gorunum.Appearance.HeaderPanel.Options.UseTextOptions = true;

        gorunum.RowHeight = EnAzSatirYuksekligi;
        gorunum.ColumnPanelRowHeight = BaslikYuksekligi;
        gorunum.OptionsView.BestFitMode = GridBestFitMode.Full;   // başlık yazısı da ölçülsün

        var durum = Durumlar.GetValue(gorunum, _ => new GridDurumu());
        durum.BosMesaj = bosMesaj;
        durum.BosIpucu = ipucu;
        durum.BosSimge = simge is null ? null : ImageResourceCache.Default.GetSvgImage(simge);
        var grid = gorunum.GridControl;

        // Kolon genişlikleri grid boyutu veya satır sayısı değişince yeniden ölçülür (her 3 sn'lik tazelemede değil,
        // yoksa kolonlar sürekli oynar). Ölçüm grid bir sonraki kez ÇİZİLDİĞİNDE yapılır: gizli sekmedeki grid hiç
        // çizilmez ve orada ölçüm yanlış olur; sekme açılıp grid ilk kez çizilince doğru ölçülür.
        grid.Resize += (_, _) =>
        {
            durum.KolonOlcumuBekliyor = true;
            SatirlariYay(gorunum);
        };
        gorunum.DataSourceChanged += (_, _) => SatirSayisiDegistiyse(gorunum, durum);
        gorunum.ColumnFilterChanged += (_, _) => SatirSayisiDegistiyse(gorunum, durum);   // filtre satır sayısını değiştirir
        grid.Paint += (_, _) =>
        {
            if (!durum.KolonOlcumuBekliyor)
                return;
            durum.KolonOlcumuBekliyor = false;
            grid.BeginInvoke(() =>   // çizim bittikten sonra (çizim sırasında düzen değişmesin)
            {
                KolonlariDengele(gorunum);
                SatirlariYay(gorunum);   // yatay kaydırma çubuğu çıktıysa satırlara kalan alan değişir
            });
        };

        // Hiç satır yokken: ortada simge + mesaj + eylem ipucu (filtre yüzünden boşsa yalnızca filtre mesajı).
        gorunum.CustomDrawEmptyForeground += (_, e) =>
        {
            bool filtreli = gorunum.ActiveFilterEnabled && !string.IsNullOrEmpty(gorunum.ActiveFilterString);
            if (filtreli)
                BosDurumuCiz(e.Cache, e.Bounds, "Filtreye uyan kayıt yok.", null, null);
            else
                BosDurumuCiz(e.Cache, e.Bounds, durum.BosMesaj, durum.BosIpucu, durum.BosSimge);
        };
    }

    private const int SimgeBoyutu = 40;

    /// <summary>
    /// Boş durumu çizer: üstte küçük simge (soluk), ortada mesaj (gövde rengi), altta soluk eylem ipucu.
    /// Üçü birlikte alanın ortasına yerleşir; olmayan parça yer kaplamaz.
    /// </summary>
    private static void BosDurumuCiz(GraphicsCache cache, Rectangle alan, string mesaj, string? ipucu, SvgImage? simge)
    {
        const TextFormatFlags bicim = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
        int genislik = Math.Max(0, Math.Min(alan.Width - 40, 520));
        int mesajYuksekligi = TextRenderer.MeasureText(mesaj, BosMesajYazisi, new Size(genislik, 0), bicim).Height;
        int ipucuYuksekligi = ipucu is null ? 0 : TextRenderer.MeasureText(ipucu, Yazilar.Etiket, new Size(genislik, 0), bicim).Height;
        int toplam = (simge is null ? 0 : SimgeBoyutu + 12) + mesajYuksekligi + (ipucu is null ? 0 : 6 + ipucuYuksekligi);

        int x = alan.Left + (alan.Width - genislik) / 2;
        int y = alan.Top + Math.Max(0, (alan.Height - toplam) / 2);

        if (simge is not null)
        {
            var kutu = new Rectangle(alan.Left + (alan.Width - SimgeBoyutu) / 2, y, SimgeBoyutu, SimgeBoyutu);
            // Simge tek renk, soluk tonda: dikkat çekmez, yalnızca boşluğu anlamlandırır.
            cache.DrawSvgImage(simge, kutu, SolukSimgePaleti());
            y += SimgeBoyutu + 12;
        }
        TextRenderer.DrawText(cache.Graphics, mesaj, BosMesajYazisi, new Rectangle(x, y, genislik, mesajYuksekligi), Tema.Metin, bicim);
        y += mesajYuksekligi + 6;
        if (ipucu is not null)
            TextRenderer.DrawText(cache.Graphics, ipucu, Yazilar.Etiket, new Rectangle(x, y, genislik, ipucuYuksekligi), Tema.IkincilMetin, bicim);
    }

    private static SvgPalette? _solukSimgePaleti;

    /// <summary>
    /// DevExpress simgelerindeki renk sınıflarının (Black, Blue, Red…) hepsini ikincil metnin zemine karışmış tonuna
    /// çeken palet. Renk Tema'dan, yani skin paletinden türetilir.
    /// </summary>
    private static SvgPalette SolukSimgePaleti()
    {
        if (_solukSimgePaleti is not null)
            return _solukSimgePaleti;
        var palet = new SvgPalette();
        var renk = Tema.Karistir(Tema.IkincilMetin, Tema.Zemin, 0.25);
        foreach (var ad in new[] { "Black", "White", "Blue", "Red", "Green", "Yellow" })
            palet.Colors.Add(new SvgColor(ad, renk));
        return _solukSimgePaleti = palet;
    }

    /// <summary>
    /// Grid'in altındaki özet şeridini bağlar. Şerit yalnızca, şerit açıkken bile satırlar ferah kalıyorsa
    /// (en az <see cref="SeritIcinSatirYuksekligi"/> px) görünür; kalabalık listede yer kaplamaz.
    /// </summary>
    public static void OzetSeridiBagla(GridView gorunum, Control serit)
    {
        var durum = Durumlar.GetValue(gorunum, _ => new GridDurumu());
        durum.OzetSeridi = serit;
        serit.Visible = false;
        SatirlariYay(gorunum);
    }

    /// <summary>Kolon başlığı değişti (ör. para birimi eklendi): kolonlar grid bir sonraki çizildiğinde yeniden ölçülür.</summary>
    public static void KolonlariYenidenOlc(GridView gorunum)
    {
        if (!Durumlar.TryGetValue(gorunum, out var durum))
            return;
        durum.KolonOlcumuBekliyor = true;
        gorunum.GridControl.Invalidate();
    }

    private static void SatirSayisiDegistiyse(GridView gorunum, GridDurumu durum)
    {
        if (durum.SatirSayisi == gorunum.DataRowCount)
            return;
        durum.SatirSayisi = gorunum.DataRowCount;
        durum.KolonOlcumuBekliyor = true;
        SatirlariYay(gorunum);
        gorunum.GridControl.Invalidate();
    }

    /// <summary>
    /// Satır yüksekliğini mevcut alana göre ayarlar: alan / satır sayısı, en az 38 en fazla 60 piksel.
    /// Şerit açıkken bile satırlar ferah kalıyorsa (en az <see cref="SeritIcinSatirYuksekligi"/> px) şeridi gösterir.
    /// Şeridin açılıp kapanması grid yüksekliğini değiştirir; karar her zaman şerit dahil toplam yüksekliğe
    /// göre verildiği için iki durum arasında gidip gelmez.
    /// </summary>
    public static void SatirlariYay(GridView gorunum)
    {
        if (!Durumlar.TryGetValue(gorunum, out var durum) || durum.Yerlesiyor)
            return;
        var grid = gorunum.GridControl;
        if (grid.Height <= 0)
            return;

        durum.Yerlesiyor = true;
        try
        {
            int veriSatiri = gorunum.DataRowCount;
            int satir = veriSatiri + (gorunum.OptionsView.ShowAutoFilterRow ? 1 : 0);   // filtre satırı da bir satır yüksekliğinde
            int sabit = SatirDisiYukseklik(gorunum);   // başlık + kaydırma çubuğu + kenarlıklar + pay

            if (durum.OzetSeridi is { } serit)
            {
                int taban = grid.Height + (serit.Visible ? serit.Height : 0);   // şerit dahil toplam
                bool goster = veriSatiri > 0 && taban - sabit - satir * (SeritIcinSatirYuksekligi + 1) >= serit.Height;
                if (serit.Visible != goster)
                    serit.Visible = goster;   // grid hemen yeniden boyutlanır (Dock)
            }

            // Her satırın altında 1 px ayırıcı çizgi var; onu da düşmezsek son satır taşar ve kaydırma çubuğu çıkar.
            // Hiç veri satırı yokken (yalnızca filtre satırı) yayılmaz: tek satır 60 px'e uzayıp garip durmasın.
            int alan = grid.ClientSize.Height - sabit - satir;
            int yukseklik = veriSatiri == 0
                ? EnAzSatirYuksekligi
                : Math.Clamp(alan / satir, EnAzSatirYuksekligi, EnFazlaSatirYuksekligi);
            if (gorunum.RowHeight != yukseklik)
                gorunum.RowHeight = yukseklik;

            SonSatirSigsin(gorunum);
        }
        finally
        {
            durum.Yerlesiyor = false;
        }
    }

    /// <summary>Hesaplanan alandan düşülen güvenlik payı (piksel): yuvarlama ve kenarlık farkları son satırı taşırmasın.</summary>
    private const int TasmaPayi = 4;

    /// <summary>
    /// Grid'in satırlar dışında kalan yüksekliği: başlık, yatay kaydırma çubuğu, kenarlıklar + güvenlik payı.
    /// Grid bir kez çizildiyse DevExpress'in kendi ölçtüğü satır alanından hesaplanır (DPI ve tema farkları dahil);
    /// henüz çizilmediyse (gizli sekme) sabitlerle tahmin edilir.
    /// </summary>
    private static int SatirDisiYukseklik(GridView gorunum)
    {
        var grid = gorunum.GridControl;
        if (gorunum.GetViewInfo() is GridViewInfo bilgi && bilgi.IsReady
            && bilgi.ViewRects.Rows.Height > 0 && bilgi.ViewRects.Bounds.Height == grid.ClientSize.Height)
        {
            return grid.ClientSize.Height - bilgi.ViewRects.Rows.Height + TasmaPayi;
        }

        int yatayCubuk = gorunum.OptionsView.ColumnAutoWidth ? 0 : SystemInformation.HorizontalScrollBarHeight;
        return BaslikYuksekligi + yatayCubuk + 4 + TasmaPayi;
    }

    /// <summary>
    /// Son kontrol: son satır hâlâ yarım görünüyorsa (dikey kaydırma çubuğu çıkacaksa) satır yüksekliğini piksel piksel
    /// küçültür. Alt sınıra (38 px) inince durur: o noktada satır çoktur ve kaydırma çubuğu zaten gereklidir.
    /// </summary>
    private static void SonSatirSigsin(GridView gorunum)
    {
        var grid = gorunum.GridControl;
        if (gorunum.RowCount == 0 || !grid.IsHandleCreated || !grid.Visible)
            return;   // gizli sekmede ölçüm yapılamaz; sekme açılınca Resize/Paint yeniden çağırır

        int sonSatir = gorunum.GetVisibleRowHandle(gorunum.RowCount - 1);
        while (gorunum.RowHeight > EnAzSatirYuksekligi
               && gorunum.TopRowIndex == 0
               && gorunum.IsRowVisible(sonSatir) != RowVisibleState.Visible)
        {
            gorunum.RowHeight--;
        }
    }

    /// <summary>
    /// Önce her kolonu içeriğine (ve başlığına) göre ölçer. Toplam genişlik grid'e sığıyorsa kolonlar grid genişliğine
    /// yayılır (ColumnAutoWidth, oranlar korunur, sağda boşluk kalmaz). Sığmıyorsa kolonlar içerik genişliğinde kalır ve
    /// yatay kaydırma çubuğu çıkar: yazılar kesilmez.
    /// </summary>
    public static void KolonlariDengele(GridView gorunum)
    {
        var grid = gorunum.GridControl;
        if (grid.Width <= 0 || gorunum.Columns.Count == 0)
            return;

        gorunum.BeginUpdate();
        try
        {
            gorunum.OptionsView.ColumnAutoWidth = false;
            gorunum.BestFitColumns();

            // Best-fit hücreleri ölçer; başlık yazısını ayrıca ölçüp büyük olanı alıyoruz ki başlık da kesilmesin.
            int toplam = 0;
            foreach (DevExpress.XtraGrid.Columns.GridColumn kolon in gorunum.VisibleColumns)
            {
                int hucre = kolon.Width + HucrePayi + (kolon.FieldName == SembolRozeti.Kolon ? RozetPayi : 0);
                int baslik = TextRenderer.MeasureText(kolon.GetCaption(), BaslikYazisi).Width + BaslikPayi;
                kolon.Width = Math.Max(hucre, baslik);
                toplam += kolon.Width;
            }

            // Satırlar alana yayıldığında dikey kaydırma çubuğu yalnızca çok satır varsa çıkar; payını o zaman ayır.
            bool dikeyCubuk = gorunum.DataRowCount * (EnAzSatirYuksekligi + 1) > grid.ClientSize.Height - SatirDisiYukseklik(gorunum);
            int kullanilabilir = grid.ClientSize.Width - (dikeyCubuk ? SystemInformation.VerticalScrollBarWidth : 0) - 4;
            gorunum.OptionsView.ColumnAutoWidth = toplam <= kullanilabilir;
        }
        finally
        {
            gorunum.EndUpdate();
        }
    }
}
