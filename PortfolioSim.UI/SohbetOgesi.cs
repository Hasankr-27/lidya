using System.Drawing.Drawing2D;
using PortfolioSim.UI.Sunum;

namespace PortfolioSim.UI;

/// <summary>
/// Sohbet alanına dizilen her öğenin (mesaj balonu, görünüm kartı) ortak atası. AsistanPaneli öğeleri bu tür üzerinden
/// yerleştirir: hangi öğe olduğunu bilmeden "verilen genişlikte ne kadar yer kaplarsın?" diye sorar (çok biçimlilik).
/// </summary>
public abstract class SohbetOgesi : Control
{
    protected const int KoseYaricapi = 10;

    /// <summary>true: sağa yaslanır (kullanıcı mesajı); false: sola (asistan).</summary>
    public bool KullanicininMi { get; }

    protected SohbetOgesi(bool kullanicininMi)
    {
        KullanicininMi = kullanicininMi;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
    }

    /// <summary>En fazla <paramref name="enGenis"/> piksel genişlikte öğenin alacağı boyut.</summary>
    public abstract Size BoyutHesapla(int enGenis);

    /// <summary>Köşelerin dışını sohbet alanının zeminiyle boyar ve yuvarlak köşeli zemini çizer.</summary>
    protected void ZeminiCiz(Graphics g, Color zemin)
    {
        g.Clear(Parent?.BackColor is { A: > 0 } arka ? arka : Tema.Zemin);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var yol = YuvarlakDortgen(new Rectangle(0, 0, Width - 1, Height - 1), KoseYaricapi);
        using var firca = new SolidBrush(zemin);
        g.FillPath(firca, yol);
    }

    protected static GraphicsPath YuvarlakDortgen(Rectangle r, int yaricap)
    {
        int d = yaricap * 2;
        var yol = new GraphicsPath();
        yol.AddArc(r.Left, r.Top, d, d, 180, 90);
        yol.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        yol.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        yol.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        yol.CloseFigure();
        return yol;
    }
}
