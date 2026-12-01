using DevExpress.Utils;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;

namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Dört grid'in (Portföy, Emirler, Yatırımlarım, Varlıklar) ortak okunabilirlik ayarları tek yerde:
/// ferah satırlar, büyük ve kalın başlıklar, büyük hücre yazısı ve grid genişliğine oturan kolonlar.
/// </summary>
public static class GridOkunabilirligi
{
    private static readonly Font HucreYazisi = new("Segoe UI", 11f);
    private static readonly Font BaslikYazisi = new("Segoe UI", 11.5f, FontStyle.Bold);

    public const int SatirYuksekligi = 38;
    public const int BaslikYuksekligi = 42;

    /// <summary>Best-fit genişliğine eklenen küçük pay (piksel); sayılar kenara yapışmasın.</summary>
    private const int HucrePayi = 8;

    /// <summary>Başlık yazısının iki yanındaki boşluk + sıralama oku için pay (piksel).</summary>
    private const int BaslikPayi = 30;

    /// <summary>Sembol rozeti yazının etrafına çerçeve çizdiği için ek pay (piksel).</summary>
    private const int RozetPayi = 18;

    /// <summary>Grid oluşturulurken bir kez çağrılır: yazı tipleri, yükseklikler ve kolon dengeleme olayları.</summary>
    public static void Uygula(GridView gorunum)
    {
        gorunum.Appearance.Row.Font = HucreYazisi;
        gorunum.Appearance.Row.Options.UseFont = true;
        gorunum.Appearance.HeaderPanel.Font = BaslikYazisi;
        gorunum.Appearance.HeaderPanel.Options.UseFont = true;
        gorunum.Appearance.HeaderPanel.TextOptions.VAlignment = VertAlignment.Center;
        gorunum.Appearance.HeaderPanel.Options.UseTextOptions = true;

        gorunum.RowHeight = SatirYuksekligi;
        gorunum.ColumnPanelRowHeight = BaslikYuksekligi;
        gorunum.OptionsView.BestFitMode = DevExpress.XtraGrid.Views.Grid.GridBestFitMode.Full;   // başlık yazısı da ölçülsün

        // Kolon genişlikleri: grid boyutu veya satır sayısı değişince yeniden dengelenir (her 3 sn'lik tazelemede değil,
        // yoksa kolonlar sürekli oynar). Ölçüm, grid bir sonraki kez ÇİZİLDİĞİNDE yapılır: gizli sekmedeki grid hiç
        // çizilmez ve orada ölçüm yanlış olur; sekme açılıp grid ilk kez çizilince doğru ölçülür.
        var durum = new DengeDurumu();
        var grid = gorunum.GridControl;
        grid.Resize += (_, _) => durum.Bekliyor = true;
        gorunum.DataSourceChanged += (_, _) =>
        {
            if (durum.SatirSayisi != gorunum.DataRowCount)
            {
                durum.SatirSayisi = gorunum.DataRowCount;
                durum.Bekliyor = true;
                grid.Invalidate();
            }
        };
        grid.Paint += (_, _) =>
        {
            if (!durum.Bekliyor)
                return;
            durum.Bekliyor = false;
            grid.BeginInvoke(() => KolonlariDengele(gorunum));   // çizim bittikten sonra (çizim sırasında düzen değişmesin)
        };
    }

    /// <summary>Bir grid'in kolon dengeleme durumu: son ölçümdeki satır sayısı ve bir sonraki çizimde ölçülmesi gerekip gerekmediği.</summary>
    private sealed class DengeDurumu
    {
        public int SatirSayisi { get; set; } = -1;
        public bool Bekliyor { get; set; } = true;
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

            int kullanilabilir = grid.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4;
            gorunum.OptionsView.ColumnAutoWidth = toplam <= kullanilabilir;
        }
        finally
        {
            gorunum.EndUpdate();
        }
    }
}
