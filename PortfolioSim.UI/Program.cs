namespace PortfolioSim.UI
{
    internal static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            // To customize application configuration such as set high DPI settings or default font,
            // see https://aka.ms/applicationconfiguration.
            ApplicationConfiguration.Initialize();
            Sunum.Tema.Uygula();   // koyu lacivert DevExpress skin'i (The Bezier / Blue Velvet), formdan önce
            DevExpress.XtraEditors.Controls.Localizer.Active = new Sunum.TurkceMetinler();   // "Evet/Hayır" düğmeleri
            Application.Run(new AnaForm());
        }
    }
}