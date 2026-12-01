using DevExpress.XtraEditors;
using DevExpress.XtraGrid.Views.Grid;

namespace PortfolioSim.UI
{
    /// <summary>
    /// Ana pencere. İş mantığı içermez: veriyi Business katmanından alır, Sunum dönüştürücüsüyle
    /// satırlara çevirip grid'lere bağlar; emir formundan gelen girdiyi doğrulayıp servise iletir.
    /// </summary>
    public partial class AnaForm : XtraForm
    {
        private const string EmirTuruPiyasa = "Piyasa";
        private const string EmirTuruLimit = "Limit";
        private const string EmirTuruStop = "Stop";

        private static readonly Color KarRengi = Color.SeaGreen;
        private static readonly Color ZararRengi = Color.Firebrick;

        public AnaForm()
        {
            InitializeComponent();

            cmbEmirTuru.SelectedIndexChanged += (_, _) => FiyatAlaniniAyarla();
            FiyatAlaniniAyarla();

            // Kâr yeşil, zarar kırmızı (grid hücrelerinde).
            gvPortfoy.RowCellStyle += (_, e) => KarZararRenklendir(gvPortfoy, e, "KarZarar", "KarZararYuzdesi", hamAlan: "KarZararSayi");
            gvVarliklar.RowCellStyle += (_, e) => KarZararRenklendir(gvVarliklar, e, "Degisim", null, hamAlan: "DegisimSayi");
        }

        /// <summary>Piyasa emrinde fiyat girilmez: emir o anki fiyattan gerçekleşir.</summary>
        private void FiyatAlaniniAyarla()
        {
            bool piyasaMi = SeciliEmirTuru == EmirTuruPiyasa;
            txtFiyat.Enabled = !piyasaMi;
            if (piyasaMi)
                txtFiyat.EditValue = null;
        }

        private string SeciliEmirTuru => cmbEmirTuru.EditValue as string ?? EmirTuruPiyasa;

        /// <summary>Pozitif değer yeşil, negatif kırmızı.</summary>
        private static Color? IsaretRengi(decimal deger) =>
            deger > 0 ? KarRengi : deger < 0 ? ZararRengi : null;

        private static void KarZararRenklendir(GridView gorunum, RowCellStyleEventArgs e, string kolon1, string? kolon2, string hamAlan)
        {
            if (e.Column.FieldName != kolon1 && e.Column.FieldName != kolon2)
                return;
            if (gorunum.GetRowCellValue(e.RowHandle, hamAlan) is decimal deger && IsaretRengi(deger) is { } renk)
                e.Appearance.ForeColor = renk;
        }
    }
}
