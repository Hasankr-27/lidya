using DevExpress.Utils;
using DevExpress.XtraEditors;
using PortfolioSim.UI.Sunum;

namespace PortfolioSim.UI;

/// <summary>
/// Sağ paneldeki "Seçili varlık" kartı: emir formunda seçilen varlığın sembol rozeti, güncel fiyatı, adı,
/// günlük değişimi (▲ yeşil / ▼ kırmızı) ve varsa pozisyon bilgisi (adet, ortalama maliyet, kâr/zarar).
/// Varlık seçili değilse "Varlık seçin" yazar. Hesap yapmaz: gösterilecek değerler hazır gelir.
/// </summary>
public sealed class SeciliVarlikKarti : PanelControl
{
    private const int Kenar = 12;
    private const int AdGenisligi = 78;   // "Ort. maliyet" gibi satır adlarının sütunu

    private static readonly Font RozetYazisi = new("Segoe UI", 10.5f, FontStyle.Bold);

    private readonly LabelControl _lblBaslik;
    private readonly LabelControl _lblBos;
    private readonly Panel _rozetAlani;
    private readonly LabelControl _lblFiyat;
    private readonly LabelControl _lblAd;
    private readonly LabelControl _lblDegisim;
    private readonly LabelControl _lblPozisyonBaslik;
    private readonly LabelControl _lblPozisyonYok;
    private readonly (LabelControl Ad, LabelControl Deger)[] _satirlar;
    private readonly (LabelControl Ad, LabelControl Deger) _adet, _maliyet, _karZarar;

    private string? _sembol;
    private Domain.Enums.Piyasa _piyasa;

    /// <summary>İçeriğin tamamının sığması için gereken yükseklik; sağ panel kartı en az bu kadar uzun yapar.</summary>
    public int IcerikYuksekligi { get; private set; } = 120;

    /// <summary>İçerik yüksekliği değişti (örn. pozisyon satırları göründü): sağ panel yeniden yerleşsin.</summary>
    public event EventHandler? IcerikYuksekligiDegisti;

    public SeciliVarlikKarti()
    {
        // Kart yüzeyi zeminden bir ton açık (paletten türetilir). Kenarlıklı PanelControl skin rengini yok saydığından
        // kenarlık dıştaki çerçeve panelinden gelir (bkz. AnaForm.SagPaneliOlustur).
        BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
        Appearance.BackColor = Tema.KartZemini;
        Appearance.Options.UseBackColor = true;

        _lblBaslik = Etiket("Seçili varlık", 9f, renk: Tema.IkincilMetin);
        // Boş durum: tek kısa açıklama; kart küçük kalır, kocaman boş kutu olmaz.
        _lblBos = Etiket("Yukarıdaki listeden bir varlık seçin; fiyatı ve pozisyonunuz burada görünür.", 9.5f, renk: Tema.IkincilMetin);
        _lblBos.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _lblBos.Appearance.TextOptions.WordWrap = WordWrap.Wrap;

        // Rozet (grid'dekiyle aynı piyasa rengi) solda, güncel fiyat aynı satırda sağda.
        _rozetAlani = new Panel { BackColor = Color.Transparent };
        _rozetAlani.Paint += (_, e) =>
        {
            if (_sembol is not null)
                SembolRozeti.RozetCiz(e.Graphics, new Rectangle(-6, 0, _rozetAlani.Width, _rozetAlani.Height), _sembol, _piyasa, RozetYazisi);
        };
        _lblFiyat = Etiket("", 16f, FontStyle.Bold);
        _lblFiyat.Appearance.Font = Yazilar.KartDegeri;   // üst paneldeki kart rakamlarıyla aynı kademe
        _lblFiyat.AutoSizeMode = LabelAutoSizeMode.None;
        _lblFiyat.Appearance.TextOptions.VAlignment = VertAlignment.Center;

        _lblAd = Etiket("", 9.5f);
        _lblAd.AutoSizeMode = LabelAutoSizeMode.None;
        _lblAd.Height = 20;
        _lblAd.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _lblDegisim = Etiket("", 10f, FontStyle.Bold);

        _lblPozisyonBaslik = Etiket("Pozisyonunuz", 9f, renk: Tema.IkincilMetin);
        _lblPozisyonYok = Etiket("Bu varlıkta pozisyonunuz yok.", 9.5f, renk: Tema.IkincilMetin);
        _adet = Satir("Adet");
        _maliyet = Satir("Ort. maliyet");
        _karZarar = Satir("Kâr/Zarar");
        _satirlar = [_adet, _maliyet, _karZarar];

        Controls.AddRange(new Control[] { _lblBaslik, _lblBos, _rozetAlani, _lblFiyat, _lblAd, _lblDegisim, _lblPozisyonBaslik, _lblPozisyonYok });
        foreach (var (ad, deger) in _satirlar)
            Controls.AddRange(new Control[] { ad, deger });

        Resize += (_, _) => Yerlestir();
        Goster(null, null, null);
    }

    /// <param name="varlik">Seçili varlık; null ise "Varlık seçin".</param>
    /// <param name="gunlukDegisimYuzde">Önceki günün kapanışına göre değişim (%); bilinmiyorsa null.</param>
    /// <param name="pozisyon">Bu varlıktaki açık pozisyon; yoksa null.</param>
    public void Goster(VarlikSatiri? varlik, decimal? gunlukDegisimYuzde, PozisyonSatiri? pozisyon)
    {
        bool secili = varlik is not null;
        _lblBos.Visible = !secili;
        foreach (var c in new Control[] { _rozetAlani, _lblFiyat, _lblAd, _lblDegisim, _lblPozisyonBaslik })
            c.Visible = secili;

        if (varlik is not null)
        {
            _sembol = varlik.Sembol;
            _piyasa = varlik.PiyasaDeger;
            _rozetAlani.Invalidate();
            // Grid'de birim ayrı kolonda; kartta fiyatın yanına yazılır ("347,79 USD").
            _lblFiyat.Text = varlik.GuncelFiyatSayi > 0 ? $"{varlik.GuncelFiyat} {varlik.ParaBirimi}" : varlik.GuncelFiyat;
            _lblAd.Text = varlik.Ad;

            if (gunlukDegisimYuzde is { } d)
            {
                _lblDegisim.Text = SatirDonusturucu.YonluYuzde(d) + "  bugün";
                _lblDegisim.Appearance.ForeColor = d > 0 ? Tema.Kar : d < 0 ? Tema.Zarar : Tema.IkincilMetin;
            }
            else
            {
                _lblDegisim.Text = "Günlük değişim: —";
                _lblDegisim.Appearance.ForeColor = Tema.IkincilMetin;
            }
        }

        bool pozisyonVar = secili && pozisyon is not null;
        _lblPozisyonYok.Visible = secili && !pozisyonVar;
        foreach (var (ad, deger) in _satirlar)
        {
            ad.Visible = pozisyonVar;
            deger.Visible = pozisyonVar;
        }
        if (pozisyon is not null)
        {
            _adet.Deger.Text = pozisyon.Adet;
            _maliyet.Deger.Text = $"{pozisyon.OrtalamaMaliyet} {pozisyon.HesapParaBirimi}";
            _karZarar.Deger.Text = $"{pozisyon.KarZarar} {pozisyon.HesapParaBirimi}  {pozisyon.KarZararYuzdesi}";
            _karZarar.Deger.Appearance.ForeColor =
                pozisyon.KarZararSayi > 0 ? Tema.Kar : pozisyon.KarZararSayi < 0 ? Tema.Zarar : Tema.Metin;
        }

        Yerlestir();
    }

    /// <summary>Kartın içindekileri yukarıdan aşağı dizer (görünmeyenler yer kaplamaz) ve gereken yüksekliği hesaplar.</summary>
    private void Yerlestir()
    {
        int genislik = Math.Max(0, ClientSize.Width - 2 * Kenar);
        int y = Kenar;

        _lblBaslik.Location = new Point(Kenar, y);
        y += _lblBaslik.Height + 6;

        if (_lblBos.Visible)
        {
            _lblBos.Width = genislik;   // yüksekliği metne göre (sarılır)
            _lblBos.Location = new Point(Kenar, y);
            YukseklikBildir(y + _lblBos.Height + Kenar);
            return;
        }

        // 1. satır: rozet + ad (sığmazsa "…"), 2. satır: güncel fiyat (büyük), 3. satır: günlük değişim.
        int rozetGenisligi = _sembol is null ? 0 : TextRenderer.MeasureText(_sembol, RozetYazisi).Width + 16;
        _rozetAlani.SetBounds(Kenar, y, rozetGenisligi, 30);
        _lblAd.SetBounds(Kenar + rozetGenisligi + 6, y + 5, Math.Max(0, genislik - rozetGenisligi - 6), 20);
        y += 34;
        _lblFiyat.SetBounds(Kenar, y, genislik, 30);
        y += 32;
        _lblDegisim.Location = new Point(Kenar, y);
        y += _lblDegisim.Height + 12;

        _lblPozisyonBaslik.Location = new Point(Kenar, y);
        y += _lblPozisyonBaslik.Height + 4;

        if (_lblPozisyonYok.Visible)
        {
            _lblPozisyonYok.Location = new Point(Kenar, y);
            y += _lblPozisyonYok.Height;
        }
        else
        {
            foreach (var (ad, deger) in _satirlar)
            {
                ad.Location = new Point(Kenar, y + 1);
                deger.SetBounds(Kenar + AdGenisligi, y, genislik - AdGenisligi, deger.Height);
                y += Math.Max(ad.Height, deger.Height) + 4;
            }
        }

        YukseklikBildir(y + Kenar);
    }

    private void YukseklikBildir(int yukseklik)
    {
        if (yukseklik == IcerikYuksekligi)
            return;
        IcerikYuksekligi = yukseklik;
        IcerikYuksekligiDegisti?.Invoke(this, EventArgs.Empty);
    }

    private static LabelControl Etiket(string metin, float punto, FontStyle stil = FontStyle.Regular, Color? renk = null)
    {
        var etiket = new LabelControl { Text = metin };
        etiket.Appearance.Font = new Font("Segoe UI", punto, stil);
        if (renk is { } r)
            etiket.Appearance.ForeColor = r;
        return etiket;
    }

    /// <summary>"Ad   değer" satırı; değer sağa yaslı.</summary>
    private static (LabelControl Ad, LabelControl Deger) Satir(string ad)
    {
        var adEtiketi = Etiket(ad, 9f, renk: Tema.IkincilMetin);
        var deger = Etiket("", 9.5f, FontStyle.Bold);
        deger.AutoSizeMode = LabelAutoSizeMode.None;
        deger.Height = 20;
        deger.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
        deger.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        return (adEtiketi, deger);
    }
}
