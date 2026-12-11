namespace PortfolioSim.UI
{
    internal static class Program
    {
        /// <summary>
        /// Uygulamanın giriş noktası: tema ve Türkçe metinler ayarlanır, ana form açılır.
        /// </summary>
        [STAThread]
        static void Main()
        {
            ApplicationConfiguration.Initialize();   // yüksek DPI ve varsayılan yazı tipi ayarları (csproj'dan)
            Sunum.Tema.Uygula();   // koyu lacivert DevExpress skin'i (The Bezier / Blue Velvet), formdan önce
            DevExpress.XtraEditors.Controls.Localizer.Active = new Sunum.TurkceMetinler();   // "Evet/Hayır" düğmeleri
            Application.Run(new AnaForm());
        }
    }
}