using DevExpress.Drawing;
using DevExpress.XtraPrinting;
using Lidya.Business.Rapor;

namespace Lidya.UI
{
    /// <summary>
    /// Business katmanının hazırladığı PortfoyRaporu'nu DevExpress XtraPrinting ile PDF'e çizer.
    /// Hesap ya da biçimlendirme yapmaz: metinler rapordan hazır gelir, burada yalnızca yerleşim ve renk vardır.
    /// Kâğıt beyaz olduğu için uygulamanın koyu tema renkleri değil, baskıya uygun koyu tonlar kullanılır.
    /// </summary>
    public static class PortfoyRaporuPdf
    {
        private static readonly Color Koyu = Color.FromArgb(28, 50, 74);
        private static readonly Color Soluk = Color.FromArgb(95, 105, 120);
        private static readonly Color Cizgi = Color.FromArgb(200, 208, 218);
        private static readonly Color BaslikZemini = Color.FromArgb(226, 233, 242);
        private static readonly Color AraSatir = Color.FromArgb(246, 248, 251);
        private static readonly Color Kar = Color.FromArgb(20, 120, 60);
        private static readonly Color Zarar = Color.FromArgb(185, 35, 35);

        /// <summary>Tablo kolonlarının sayfa genişliğine oranı (toplam 1). Sembol dar, tutarlar geniş.</summary>
        private static readonly float[] KolonOranlari = [0.10f, 0.09f, 0.17f, 0.16f, 0.17f, 0.17f, 0.14f];

        /// <summary>Raporu verilen yola PDF olarak yazar. Dosya açıksa ya da yazılamıyorsa IOException fırlar.</summary>
        public static void Kaydet(PortfoyRaporu rapor, string dosyaYolu)
        {
            using var ps = new PrintingSystem();
            var link = new Link(ps)
            {
                PaperKind = DevExpress.Drawing.Printing.DXPaperKind.A4,
                Landscape = false,
                Margins = new System.Drawing.Printing.Margins(50, 50, 50, 50),
            };
            link.CreateDetailArea += (_, e) => Ciz(rapor, e.Graph);
            link.CreateDocument();

            ps.Document.Name = rapor.Baslik;
            ps.ExportOptions.Pdf.DocumentOptions.Title = rapor.Baslik;
            ps.ExportOptions.Pdf.DocumentOptions.Application = "Lidya";
            ps.ExportToPdf(dosyaYolu);
        }

        private static void Ciz(PortfoyRaporu rapor, BrickGraphics g)
        {
            float genislik = g.ClientPageSize.Width;
            float y = 0;

            // ---- Başlık ve üst bilgi ----
            y = Metin(g, rapor.Baslik, 0, y, genislik, 34, new Font("Segoe UI Semibold", 18f), Koyu);
            y += 4;
            y = BilgiSatiri(g, "Simülasyon", rapor.SimulasyonAdi, y, genislik);
            y = BilgiSatiri(g, "Oluşturulma", rapor.OlusturmaZamani, y, genislik);
            y = BilgiSatiri(g, "Nakit bakiye", rapor.NakitBakiye, y, genislik);
            y += 14;

            // ---- Pozisyon tablosu ----
            y = Metin(g, "Pozisyonlar", 0, y, genislik, 22, new Font("Segoe UI Semibold", 11f), Koyu);
            float[] kolonX = new float[KolonOranlari.Length + 1];
            for (int i = 0; i < KolonOranlari.Length; i++)
                kolonX[i + 1] = kolonX[i] + KolonOranlari[i] * genislik;

            const float satirYuksekligi = 22;
            var basliklar = rapor.KolonBasliklari;
            for (int i = 0; i < basliklar.Count; i++)
                Hucre(g, basliklar[i], kolonX[i], y, kolonX[i + 1] - kolonX[i], satirYuksekligi,
                      new Font("Segoe UI Semibold", 8.5f), Koyu, BaslikZemini, sagaYasli: i > 0);
            y += satirYuksekligi;

            if (rapor.Satirlar.Count == 0)
            {
                y = Metin(g, PortfoyRaporu.BosPortfoyNotu, 0, y + 6, genislik, 20, new Font("Segoe UI", 9.5f), Soluk);
            }
            else
            {
                var yazi = new Font("Segoe UI", 9f);
                for (int s = 0; s < rapor.Satirlar.Count; s++)
                {
                    var satir = rapor.Satirlar[s];
                    string[] degerler = [satir.Sembol, satir.Adet, satir.OrtalamaMaliyet, satir.GuncelFiyat,
                                         satir.GuncelDeger, satir.KarZarar, satir.KarZararYuzdesi];
                    Color zemin = s % 2 == 1 ? AraSatir : Color.White;
                    Color kzRengi = KarZararRengi(satir.KarZararDegeri);
                    for (int i = 0; i < degerler.Length; i++)
                        Hucre(g, degerler[i], kolonX[i], y, kolonX[i + 1] - kolonX[i], satirYuksekligi,
                              i == 0 ? new Font("Segoe UI Semibold", 9f) : yazi,
                              i >= 5 ? kzRengi : Koyu, zemin, sagaYasli: i > 0);
                    y += satirYuksekligi;
                }
            }
            y += 16;

            // ---- Toplamlar ----
            y = BilgiSatiri(g, "Toplam portföy değeri", rapor.ToplamPortfoyDegeri, y, genislik, kalin: true);
            y = BilgiSatiri(g, "Toplam kâr/zarar", rapor.ToplamKarZarar, y, genislik, kalin: true,
                            degerRengi: KarZararRengi(rapor.ToplamKarZararDegeri));
            y += 24;

            // ---- Alt bilgi: veri kaynağı ve uyarı ----
            g.DrawLine(new PointF(0, y), new PointF(genislik, y), Cizgi, 1);
            y += 8;
            y = Metin(g, rapor.VeriKaynagi, 0, y, genislik, 0, new Font("Segoe UI", 8.5f), Soluk);
            Metin(g, rapor.Uyari, 0, y + 2, genislik, 0, new Font("Segoe UI Semibold", 9f), Zarar);
        }

        private static Color KarZararRengi(decimal deger) => deger > 0 ? Kar : deger < 0 ? Zarar : Koyu;

        /// <summary>"Etiket:  değer" satırı; etiket soluk, değer koyu. Bir sonraki satırın y'sini döndürür.</summary>
        private static float BilgiSatiri(BrickGraphics g, string etiket, string deger, float y, float genislik,
                                         bool kalin = false, Color? degerRengi = null)
        {
            const float etiketGenisligi = 190, yukseklik = 20;
            Metin(g, etiket, 0, y, etiketGenisligi, yukseklik, new Font("Segoe UI", 10f), Soluk);
            Metin(g, deger, etiketGenisligi, y, genislik - etiketGenisligi, yukseklik,
                  new Font(kalin ? "Segoe UI Semibold" : "Segoe UI", 10f), degerRengi ?? Koyu);
            return y + yukseklik;
        }

        /// <summary>Kenarlıksız metin. yukseklik 0 ise metnin sarılmış yüksekliği ölçülür. Alttaki y'yi döndürür.</summary>
        private static float Metin(BrickGraphics g, string metin, float x, float y, float genislik, float yukseklik,
                                   Font yazi, Color renk)
        {
            g.Font = yazi;
            g.BackColor = Color.Transparent;
            g.StringFormat = new BrickStringFormat(DXStringAlignment.Near, DXStringAlignment.Center);
            if (yukseklik <= 0)
                yukseklik = g.MeasureString(metin, (int)genislik).Height + 4;
            g.DrawString(metin, renk, new RectangleF(x, y, genislik, yukseklik), BorderSide.None);
            return y + yukseklik;
        }

        /// <summary>Tablo hücresi: zemin, alt çizgi ve iç boşluklu metin.</summary>
        private static void Hucre(BrickGraphics g, string metin, float x, float y, float genislik, float yukseklik,
                                  Font yazi, Color renk, Color zemin, bool sagaYasli)
        {
            g.Font = yazi;
            g.BackColor = zemin;
            g.BorderColor = Cizgi;
            g.StringFormat = new BrickStringFormat(sagaYasli ? DXStringAlignment.Far : DXStringAlignment.Near, DXStringAlignment.Center);
            var brick = g.DrawString(metin, renk, new RectangleF(x, y, genislik, yukseklik), BorderSide.Bottom);
            brick.Padding = new PaddingInfo(4, 4, 0, 0);
        }
    }
}
