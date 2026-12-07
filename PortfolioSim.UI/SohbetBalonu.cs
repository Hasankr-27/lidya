namespace PortfolioSim.UI;

/// <summary>
/// Sohbetteki tek bir mesaj balonu: köşeleri yuvarlatılmış zemin ve içinde satır kaydırmalı metin.
/// Kullanıcı balonu mavi tonlu (sağda), asistan balonu zeminden biraz açık (solda); konumu AsistanPaneli belirler.
/// Metin TextRenderer ile hem ölçülür hem çizilir, böylece hesaplanan boyut ile çizilen metin birebir aynıdır.
/// </summary>
public sealed class SohbetBalonu : SohbetOgesi
{
    private static readonly Padding IcBosluk = new(12, 8, 12, 9);
    private const TextFormatFlags Bicim = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;

    /// <summary>
    /// Boyut bu metne göre hesaplanır (verilmezse Text). "Asistan yazıyor..." gibi metni değişen balonda
    /// en uzun hâli verilir; noktalar eklenince metin alt satıra kayıp kırpılmaz.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? OlcumMetni { get; set; }

    public SohbetBalonu(string metin, bool kullanicininMi, Font yazi, Color zemin, Color yaziRengi) : base(kullanicininMi)
    {
        Text = metin;
        Font = yazi;
        BackColor = zemin;
        ForeColor = yaziRengi;
    }

    /// <summary>Metni <paramref name="enGenis"/> piksele sığdırınca balonun alacağı boyut (kısa metinde dar balon).</summary>
    public override Size BoyutHesapla(int enGenis)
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
        ZeminiCiz(e.Graphics, BackColor);
        var metinAlani = new Rectangle(IcBosluk.Left, IcBosluk.Top, Width - IcBosluk.Horizontal, Height - IcBosluk.Vertical);
        TextRenderer.DrawText(e.Graphics, Text, Font, metinAlani, ForeColor, Bicim);
    }
}
