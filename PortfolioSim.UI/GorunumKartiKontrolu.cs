using PortfolioSim.Business.Gorunum;
using PortfolioSim.UI.Sunum;

namespace PortfolioSim.UI;

/// <summary>
/// Asistan sohbetinde seçili varlığın "Görünüm" kartı. İş mantığı içermez: değerleri ve satırları Business katmanı
/// (GorunumKartiHesaplayici, GorunumKartiMetni) üretir; bu sınıf yalnızca yerleştirir ve renklendirir.
///
///   ┃ Görünüm kartı · AAPL — Apple                       koddan hesaplandı · 21:30
///   ┃ ANALİST GÖRÜNÜMÜ
///   ┃   Eğilim             Olumlu ▲                     (yeşil)
///   ┃   Sayılar            Al 33 (...) · Tut 13 · Sat 5 ...
///   ┃   Kaynak             Finnhub, 01.12.2026 dönemi
///   ┃ FİYAT HEDEFİ ...
///   ┃ TEKNİK GÖRÜNÜM ...
///   ┃ ───────────────────────────────────────────────
///   ┃ Analist beklentileri bir tahmindir, ... yatırım tavsiyesi değildir.
///
/// Ölçme ve çizme aynı yerleşim hesabını (Yerlesim) kullanır; böylece ölçülen boyutla çizilen kart birebir aynıdır.
/// </summary>
public sealed class GorunumKartiKontrolu : SohbetOgesi
{
    private const TextFormatFlags Bicim = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
    private const int Kenar = 14;
    private const int SeritGenisligi = 4;
    private const int EtiketGenisligi = 170;
    private const int SatirArasi = 3;
    private const int BolumArasi = 10;

    private static readonly Font BaslikYazisi = new("Segoe UI", 11.5f, FontStyle.Bold);
    private static readonly Font AltBaslikYazisi = new("Segoe UI", 9f);
    private static readonly Font BolumYazisi = new("Segoe UI", 9f, FontStyle.Bold);
    private static readonly Font EtiketYazisi = new("Segoe UI", 10f);
    private static readonly Font DegerYazisi = new("Segoe UI", 10.5f);
    private static readonly Font KalinDegerYazisi = new("Segoe UI", 10.5f, FontStyle.Bold);
    private static readonly Font NotYazisi = new("Segoe UI", 9.5f, FontStyle.Italic);
    private static readonly Font UyariYazisi = new("Segoe UI", 9.5f, FontStyle.Bold);

    private readonly GorunumKarti _kart;
    private readonly IReadOnlyList<KartSatiri> _satirlar;
    private readonly Color _zemin;

    /// <summary>Çizilecek tek bir metin parçası.</summary>
    private readonly record struct Parca(string Metin, Font Yazi, Color Renk, Rectangle Alan);

    public GorunumKarti Kart => _kart;

    public GorunumKartiKontrolu(GorunumKarti kart, Color zemin) : base(kullanicininMi: false)
    {
        _kart = kart;
        _satirlar = GorunumKartiMetni.Satirlar(kart);
        _zemin = zemin;
    }

    public override Size BoyutHesapla(int enGenis)
    {
        var (_, yukseklik) = Yerlesim(enGenis);
        return new Size(enGenis, yukseklik);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ZeminiCiz(e.Graphics, _zemin);

        // Soldaki renkli şerit: kartı sıradan mesaj balonlarından ayırır.
        using (var serit = new SolidBrush(Tema.Vurgu))
            e.Graphics.FillRectangle(serit, 0, KoseYaricapi, SeritGenisligi, Height - 2 * KoseYaricapi);

        var (parcalar, _) = Yerlesim(Width);
        foreach (var p in parcalar)
        {
            if (p.Metin == "—")   // ayırıcı çizgi
            {
                using var kalem = new Pen(Tema.Karistir(_zemin, Tema.Metin, 0.25));
                e.Graphics.DrawLine(kalem, p.Alan.Left, p.Alan.Top, p.Alan.Right, p.Alan.Top);
                continue;
            }
            TextRenderer.DrawText(e.Graphics, p.Metin, p.Yazi, p.Alan, p.Renk, Bicim);
        }
    }

    /// <summary>Kartın bütün metin parçalarını verilen genişliğe göre alt alta dizer; toplam yüksekliği de verir.</summary>
    private (List<Parca> Parcalar, int Yukseklik) Yerlesim(int genislik)
    {
        var parcalar = new List<Parca>();
        int sol = SeritGenisligi + Kenar;
        int icGenislik = Math.Max(120, genislik - sol - Kenar);
        int y = 10;

        Parca Ekle(string metin, Font yazi, Color renk, int x, int w)
        {
            var olcu = TextRenderer.MeasureText(metin, yazi, new Size(w, int.MaxValue), Bicim);
            var p = new Parca(metin, yazi, Okunur(renk), new Rectangle(x, y, w, olcu.Height));
            parcalar.Add(p);
            return p;
        }

        // Başlık
        y += Ekle($"Görünüm kartı · {_kart.Sembol} — {_kart.Ad}", BaslikYazisi, Tema.Metin, sol, icGenislik).Alan.Height;
        y += Ekle($"Bütün değerler koddan hesaplanmıştır (yapay zeka üretmez) · {_kart.HesaplanmaZamaniUtc.ToLocalTime():dd.MM.yyyy HH:mm}",
            AltBaslikYazisi, Tema.IkincilMetin, sol, icGenislik).Alan.Height;

        // Bölümler: başlık + "etiket | değer" satırları
        int degerX = sol + EtiketGenisligi;
        int degerGenisligi = Math.Max(80, icGenislik - EtiketGenisligi);
        foreach (var bolum in _satirlar.GroupBy(s => s.Bolum))
        {
            y += BolumArasi;
            y += Ekle(GorunumKartiMetni.BolumAdi(bolum.Key).ToUpper(new System.Globalization.CultureInfo("tr-TR")),
                BolumYazisi, Tema.Vurgu, sol, icGenislik).Alan.Height + SatirArasi;

            foreach (var satir in bolum)
            {
                var etiket = Ekle(satir.Etiket, EtiketYazisi, Tema.IkincilMetin, sol + 8, EtiketGenisligi - 12);
                var deger = Ekle(satir.Deger, DegerYazisiSec(satir.Ton), TonRengi(satir.Ton), degerX, degerGenisligi);
                y += Math.Max(etiket.Alan.Height, deger.Alan.Height) + SatirArasi;
            }
        }

        // Ayırıcı + sabit uyarı
        y += BolumArasi;
        parcalar.Add(new Parca("—", EtiketYazisi, Tema.Metin, new Rectangle(sol, y, icGenislik, 1)));
        y += 8;
        y += Ekle(GorunumKarti.SabitUyari, UyariYazisi, Tema.Uyari, sol, icGenislik).Alan.Height;

        return (parcalar, y + 12);
    }

    private static Font DegerYazisiSec(KartTonu ton) => ton switch
    {
        KartTonu.Olumlu or KartTonu.Olumsuz or KartTonu.Karisik => KalinDegerYazisi,
        KartTonu.Eksik or KartTonu.Not => NotYazisi,
        _ => DegerYazisi,
    };

    /// <summary>Renk yalnızca anlamı gösterir: olumlu yeşil, olumsuz kırmızı, karışık sarı, eksik/kaynak soluk.</summary>
    private static Color TonRengi(KartTonu ton) => ton switch
    {
        KartTonu.Olumlu => Tema.Kar,
        KartTonu.Olumsuz => Tema.Zarar,
        KartTonu.Karisik => Tema.Uyari,
        KartTonu.Eksik or KartTonu.Kaynak or KartTonu.Not => Tema.IkincilMetin,
        _ => Tema.Metin,
    };

    /// <summary>
    /// Metin kart zemininde okunmuyorsa (WCAG 4,5:1) yeterli olana kadar beyaza doğru açılır; ton korunur
    /// (yeşil yine yeşilimsi kalır, anlam kaybolmaz).
    /// </summary>
    private Color Okunur(Color renk)
    {
        for (double oran = 0; oran <= 1.0; oran += 0.05)
        {
            var aday = Tema.Karistir(renk, Color.White, oran);
            if (Tema.Kontrast(aday, _zemin) >= 4.5)
                return aday;
        }
        return Color.White;
    }
}
