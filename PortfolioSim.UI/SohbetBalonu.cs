using System.Drawing.Drawing2D;
using PortfolioSim.UI.Sunum;

namespace PortfolioSim.UI;

/// <summary>
/// Sohbetteki tek bir mesaj balonu: köşeleri yuvarlatılmış zemin ve içinde satır kaydırmalı metin.
/// Kullanıcı balonu mavi tonlu (sağda), asistan balonu zeminden biraz açık (solda); konumu AsistanPaneli belirler.
/// Metin TextRenderer ile hem ölçülür hem çizilir, böylece hesaplanan boyut ile çizilen metin birebir aynıdır.
/// </summary>
public sealed class SohbetBalonu : Control
{
    private static readonly Padding IcBosluk = new(12, 8, 12, 9);
    private const int KoseYaricapi = 10;
    private const TextFormatFlags Bicim = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;

    public bool KullanicininMi { get; }

    /// <summary>
    /// Boyut bu metne göre hesaplanır (verilmezse Text). "Asistan yazıyor..." gibi metni değişen balonda
    /// en uzun hâli verilir; noktalar eklenince metin alt satıra kayıp kırpılmaz.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? OlcumMetni { get; set; }

    public SohbetBalonu(string metin, bool kullanicininMi, Font yazi, Color zemin, Color yaziRengi)
    {
        KullanicininMi = kullanicininMi;
        Text = metin;
        Font = yazi;
        BackColor = zemin;
        ForeColor = yaziRengi;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
    }

    /// <summary>Metni <paramref name="enGenis"/> piksele sığdırınca balonun alacağı boyut (kısa metinde dar balon).</summary>
    public Size BoyutHesapla(int enGenis)
    {
        int metinGenisligi = Math.Max(20, enGenis - IcBosluk.Horizontal);
        var olcu = TextRenderer.MeasureText(OlcumMetni ?? Text, Font, new Size(metinGenisligi, int.MaxValue), Bicim);
        return new Size(Math.Min(enGenis, olcu.Width + IcBosluk.Horizontal + 2), olcu.Height + IcBosluk.Vertical);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // Köşelerin dışı sohbet alanının zemini olsun.
        e.Graphics.Clear(Parent?.BackColor is { A: > 0 } arka ? arka : Tema.Zemin);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        using (var yol = YuvarlakDortgen(new Rectangle(0, 0, Width - 1, Height - 1), KoseYaricapi))
        using (var firca = new SolidBrush(BackColor))
            e.Graphics.FillPath(firca, yol);

        var metinAlani = new Rectangle(IcBosluk.Left, IcBosluk.Top, Width - IcBosluk.Horizontal, Height - IcBosluk.Vertical);
        TextRenderer.DrawText(e.Graphics, Text, Font, metinAlani, ForeColor, Bicim);
    }

    private static GraphicsPath YuvarlakDortgen(Rectangle r, int yaricap)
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
