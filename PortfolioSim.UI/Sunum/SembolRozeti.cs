using System.Drawing.Drawing2D;
using DevExpress.XtraGrid.Views.Base;
using DevExpress.XtraGrid.Views.Grid;
using PortfolioSim.Domain.Enums;

namespace PortfolioSim.UI.Sunum;

/// <summary>Sembol rozeti çizilebilen grid satırı: Portföy, Emirler ve Varlıklar satırları bunu uygular.</summary>
public interface IRozetliSatir
{
    string Sembol { get; }
    Piyasa PiyasaDeger { get; }
}

/// <summary>
/// Sembol kolonunu renkli bir rozet içinde kalın yazar. Renk piyasaya göre: ABD mavi, BIST yeşil, Döviz sarı.
/// Koyu temada dolgular açık tondadır ve yazı koyu laciverttir (Tema), böylece hem zeminden ayrışır hem okunur.
/// Şirket logosu kullanılmaz (logolar marka hakkına tabidir); rozet hem temiz durur hem sorunsuzdur.
/// </summary>
public static class SembolRozeti
{
    public const string Kolon = "Sembol";

    private static readonly Font RozetYazisi = new("Segoe UI", 10.5f, FontStyle.Bold);

    public static Color Renk(Piyasa piyasa) => piyasa switch
    {
        Piyasa.ABD => Tema.RozetABD,       // mavi
        Piyasa.BIST => Tema.RozetBIST,     // yeşil
        Piyasa.Doviz => Tema.RozetDoviz,   // sarı
        _ => Tema.IkincilMetin,
    };

    /// <summary>GridView.CustomDrawCell olayına bağlanır; sadece Sembol kolonunu çizer, diğerlerine dokunmaz.</summary>
    public static void Ciz(GridView gorunum, RowCellCustomDrawEventArgs e)
    {
        if (e.Column.FieldName != Kolon || gorunum.GetRow(e.RowHandle) is not IRozetliSatir satir)
            return;

        // Önce hücrenin normal arka planı (seçim ve fiyat vurgusu rengi dahil).
        e.Appearance.FillRectangle(e.Cache, e.Bounds);
        RozetCiz(e.Cache.Graphics, e.Bounds, satir.Sembol, satir.PiyasaDeger, RozetYazisi);
        e.Handled = true;   // varsayılan metin çizimini atla
    }

    /// <summary>
    /// Rozeti verilen alanın soluna, dikeyde ortalı çizer (grid hücresi ve "Seçili varlık" kartı ortak kullanır).
    /// </summary>
    public static void RozetCiz(Graphics g, Rectangle alan, string sembol, Piyasa piyasa, Font yazi)
    {
        var eskiKip = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var yaziBoyu = g.MeasureString(sembol, yazi);
        int yukseklik = Math.Min(alan.Height - 8, (int)yaziBoyu.Height + 6);
        var rozet = new Rectangle(
            alan.X + 6,
            alan.Y + (alan.Height - yukseklik) / 2,
            (int)yaziBoyu.Width + 12,
            yukseklik);

        using (var yol = YuvarlakDikdortgen(rozet, yaricap: 6))
        using (var firca = new SolidBrush(Renk(piyasa)))
            g.FillPath(firca, yol);

        using var bicim = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var yaziFircasi = new SolidBrush(Tema.RozetYazisi);
        g.DrawString(sembol, yazi, yaziFircasi, rozet, bicim);

        g.SmoothingMode = eskiKip;
    }

    private static GraphicsPath YuvarlakDikdortgen(Rectangle r, int yaricap)
    {
        int c = yaricap * 2;
        var yol = new GraphicsPath();
        yol.AddArc(r.X, r.Y, c, c, 180, 90);
        yol.AddArc(r.Right - c, r.Y, c, c, 270, 90);
        yol.AddArc(r.Right - c, r.Bottom - c, c, c, 0, 90);
        yol.AddArc(r.X, r.Bottom - c, c, c, 90, 90);
        yol.CloseFigure();
        return yol;
    }
}
