using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Business.Motor;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;
using PortfolioSim.UI.Sunum;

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

        private const string DemoHesapAdi = "Demo Hesap";
        private const decimal DemoBaslangicBakiyesi = 100_000m;

        private static readonly Color KarRengi = Color.SeaGreen;
        private static readonly Color ZararRengi = Color.Firebrick;

        // ---- Business katmanı nesneleri (ConsoleDemo ile aynı kurulum) ----
        // Döviz çiftleri: Frankfurter/TCMB günlük kuru + simüle gün içi hareket. ABD ve BIST hisseleri: simülasyon.
        // Kur çevirisi (örn. AAPL USD → TRY hesap): önce Frankfurter günlük kuru, alınamazsa simülasyon.
        private readonly HttpClient _http = new();
        private readonly SimuleFiyatSaglayici _piyasa = new(oynaklik: 0.005m);   // her adımda en fazla ±%0,5
        private readonly FrankfurterKurServisi _frankfurter;
        private readonly YedekliKurServisi _kurServisi;
        private readonly BilesikFiyatSaglayici _fiyatlar;
        private readonly EmirMotoru _motor;
        private readonly PortfoyHesaplayici _hesaplayici;

        /// <summary>Veritabanı oturumu; form açılınca kurulur, kapanınca bırakılır.</summary>
        private PortfoySimOturumu? _oturum;
        private int _hesapId;

        // Varlıklar sekmesindeki "Değişim" kolonu için: son ve bir önceki fiyat güncellemesindeki fiyatlar.
        private readonly Dictionary<string, decimal> _sonFiyatlar = new();
        private readonly Dictionary<string, decimal> _oncekiFiyatlar = new();

        /// <summary>Veritabanı dosyası exe'nin yanında durur; uygulama nereden başlatılırsa başlatılsın aynı dosya kullanılır.</summary>
        private static string VeritabaniYolu => Path.Combine(AppContext.BaseDirectory, "portfoysim.db");

        public AnaForm()
        {
            InitializeComponent();

            _frankfurter = new FrankfurterKurServisi(_http, VeritabaniKurOnbellegi.DosyaIle(VeritabaniYolu));
            _kurServisi = new YedekliKurServisi(_frankfurter, new SimuleKurServisi(_piyasa));
            _fiyatlar = new BilesikFiyatSaglayici(_piyasa);
            _fiyatlar.SaglayiciKaydet(Piyasa.Doviz, new DovizFiyatSaglayici(_frankfurter, _piyasa));
            _motor = new EmirMotoru(_fiyatlar, _kurServisi, komisyonOrani: 0.001m);   // binde 1 komisyon
            _hesaplayici = new PortfoyHesaplayici(_fiyatlar, _kurServisi);

            cmbEmirTuru.SelectedIndexChanged += (_, _) => FiyatAlaniniAyarla();
            FiyatAlaniniAyarla();
            lueVarlik.EditValueChanged += (_, _) => SeciliFiyatiGoster();

            // Kâr yeşil, zarar kırmızı (grid hücrelerinde).
            gvPortfoy.RowCellStyle += (_, e) => KarZararRenklendir(gvPortfoy, e, "KarZarar", "KarZararYuzdesi", hamAlan: "KarZararSayi");
            gvVarliklar.RowCellStyle += (_, e) => KarZararRenklendir(gvVarliklar, e, "Degisim", null, hamAlan: "DegisimSayi");

            Shown += async (_, _) => await AcilistaYukleAsync();
        }

        // ================= Açılış =================

        /// <summary>
        /// Veritabanını hazırlar (migration + varlık kataloğu), günlük kurları yükler, hesap yoksa demo hesap açar.
        /// Form önce görünür, veri arkadan gelir; migration arka planda çalıştığı için pencere donmaz.
        /// </summary>
        private async Task AcilistaYukleAsync()
        {
            KontrolleriEtkinlestir(false);
            BilgiYaz("Veritabanı hazırlanıyor...");

            try
            {
                _oturum = await Task.Run(() => PortfoySimOturumu.DosyaIleAc(_motor, VeritabaniYolu));

                BilgiYaz("Günlük döviz kurları yükleniyor...");
                string? kurUyarisi = null;
                try
                {
                    await _frankfurter.KurlariGetirAsync();   // günde bir ağ isteği, sonrası önbellek
                }
                catch (PortfoySimException ex)
                {
                    // Uygulama çalışmaya devam eder: döviz ve çeviriler simülasyondan gelir.
                    kurUyarisi = $"Gerçek kur alınamadı, döviz fiyatları simülasyondan gelecek. ({ex.Message})";
                }

                var hesap = _oturum.Hesaplar.Listele().FirstOrDefault();
                if (hesap is null)
                {
                    hesap = _oturum.Hesaplar.Olustur(DemoHesapAdi);   // varsayılan para birimi TRY
                    _oturum.Hesaplar.ParaYatir(hesap.Id, DemoBaslangicBakiyesi);
                }
                _hesapId = hesap.Id;
                Text = $"PortfolioSim — Portföy ve Emir Simülatörü  [{hesap.Ad}, {hesap.ParaBirimi}]";

                await TumunuYenileAsync();
                BilgiYaz(kurUyarisi ?? "");
                KontrolleriEtkinlestir(true);
            }
            catch (Exception ex)
            {
                // Veritabanı açılamazsa uygulama çökmesin; kullanıcı nedenini görsün.
                HataYaz($"Uygulama başlatılamadı: {ex.Message}");
            }
        }

        // ================= Ekranı tazeleme =================

        /// <summary>Özet etiketlerini, üç grid'i ve kaynak bilgisini Business katmanından yeniden doldurur.</summary>
        private async Task TumunuYenileAsync()
        {
            if (_oturum is null)
                return;

            var hesap = _oturum.Hesaplar.Getir(_hesapId);
            var ozet = await _hesaplayici.HesaplaAsync(hesap);

            // Portföy
            var pozisyonVarliklari = hesap.Pozisyonlar.ToDictionary(p => p.Varlik.Sembol, p => p.Varlik);
            var pozisyonSatirlari = ozet.Pozisyonlar
                .Select(d => SatirDonusturucu.PozisyonaCevir(d, pozisyonVarliklari[d.Sembol], ozet.ParaBirimi))
                .ToList();

            // Emirler (gerçekleşenlerin fiyatı ve tutarı işlem kaydından)
            var islemler = _oturum.Islemler.HesabinIslemleri(_hesapId).ToDictionary(i => i.EmirId);
            var emirler = _oturum.Emirler.HesabinEmirleri(_hesapId);
            var emirSatirlari = emirler
                .Select(e => SatirDonusturucu.EmreCevir(e, islemler.GetValueOrDefault(e.Id), hesap.ParaBirimi))
                .ToList();

            // Varlıklar ve güncel fiyatları
            var varliklar = _oturum.Varliklar.Listele();
            var varlikSatirlari = new List<VarlikSatiri>();
            foreach (var varlik in varliklar)
            {
                decimal? fiyat = await FiyatAlAsync(varlik);
                if (fiyat is { } f)
                    _sonFiyatlar[varlik.Sembol] = f;

                varlikSatirlari.Add(SatirDonusturucu.VarligaCevir(
                    varlik, fiyat,
                    _oncekiFiyatlar.TryGetValue(varlik.Sembol, out var onceki) ? onceki : null,
                    _fiyatlar.KullanilanKaynaklar.GetValueOrDefault(varlik.Sembol)));
            }

            Bagla(gridPortfoy, gvPortfoy, pozisyonSatirlari);
            Bagla(gridEmirler, gvEmirler, emirSatirlari);
            Bagla(gridVarliklar, gvVarliklar, varlikSatirlari);
            if (!lueVarlik.IsPopupOpen)
                lueVarlik.Properties.DataSource = varlikSatirlari;

            OzetiGoster(ozet, emirler.Count(e => e.Durum == EmirDurumu.Bekliyor));
            SeciliFiyatiGoster();
            KaynakBilgisiniGoster(varliklar);
        }

        /// <summary>Tek bir varlığın fiyatı; alınamazsa null (grid'de "alınamadı" yazar, uygulama durmaz).</summary>
        private async Task<decimal?> FiyatAlAsync(Varlik varlik)
        {
            try
            {
                return await _fiyatlar.GuncelFiyatAlAsync(varlik);
            }
            catch (PortfoySimException)
            {
                return null;
            }
        }

        /// <summary>
        /// Listeyi grid'e bağlar; odaktaki satır ve kaydırma konumu korunur, böylece her 3 saniyede
        /// bir yenilenen grid kullanıcının baktığı yerden kaymaz. Generic: üç satır türü için de aynı metod.
        /// </summary>
        private static void Bagla<T>(GridControl grid, GridView gorunum, List<T> satirlar)
        {
            int odak = gorunum.FocusedRowHandle;
            int ustSatir = gorunum.TopRowIndex;

            grid.DataSource = satirlar;

            if (odak >= 0 && odak < satirlar.Count)
                gorunum.FocusedRowHandle = odak;
            gorunum.TopRowIndex = ustSatir;
        }

        private void OzetiGoster(PortfoyOzeti ozet, int bekleyenEmirSayisi)
        {
            lblPortfoyDegeri.Text = SatirDonusturucu.Para(ozet.ToplamDeger, ozet.ParaBirimi);
            lblNakit.Text = SatirDonusturucu.Para(ozet.Nakit, ozet.ParaBirimi);
            lblKarZarar.Text = SatirDonusturucu.IsaretliPara(ozet.ToplamKarZarar, ozet.ParaBirimi);
            lblKarZarar.Appearance.ForeColor = IsaretRengi(ozet.ToplamKarZarar) ?? Color.Empty;
            lblBekleyenEmir.Text = bekleyenEmirSayisi.ToString();
        }

        /// <summary>Emir formunda seçili varlığın güncel fiyatını gösterir (limit/stop fiyatı girerken yol gösterir).</summary>
        private void SeciliFiyatiGoster()
        {
            var satir = lueVarlik.GetSelectedDataRow() as VarlikSatiri;
            lblSeciliFiyat.Text = satir is null ? " " : $"Güncel fiyat: {satir.GuncelFiyat}";
        }

        /// <summary>Alt çubukta: her piyasanın fiyatı hangi kaynaktan geliyor, döviz kuru hangi güne ait.</summary>
        private void KaynakBilgisiniGoster(IReadOnlyList<Varlik> varliklar)
        {
            // Aynı kaynağı kullanan piyasalar tek grupta: "ABD, BIST: Simülasyon | Döviz: Frankfurter/TCMB + ..."
            var parcalar = varliklar
                .GroupBy(v => v.Piyasa)
                .Select(g => (Piyasa: SatirDonusturucu.PiyasaAdi(g.Key),
                              Kaynak: _fiyatlar.KullanilanKaynaklar.GetValueOrDefault(g.First().Sembol) ?? "—"))
                .GroupBy(p => p.Kaynak)
                .Select(g => $"{string.Join(", ", g.Select(p => p.Piyasa))}: {g.Key}");

            string kurTarihi = _frankfurter.SonKurlar is { } kurlar
                ? $" (TCMB kuru {kurlar.KurTarihi:dd.MM.yyyy})"
                : "";

            lblKaynak.Text = "Kaynak — " + string.Join(" | ", parcalar) + kurTarihi;
            lblKaynak.ToolTip = lblKaynak.Text + Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine, _fiyatlar.Gunluk.Concat(_kurServisi.Gunluk).TakeLast(15));
        }

        // ================= Emir formu yardımcıları =================

        /// <summary>Piyasa emrinde fiyat girilmez: emir o anki fiyattan gerçekleşir.</summary>
        private void FiyatAlaniniAyarla()
        {
            bool piyasaMi = SeciliEmirTuru == EmirTuruPiyasa;
            txtFiyat.Enabled = !piyasaMi;
            if (piyasaMi)
                txtFiyat.EditValue = null;
        }

        private string SeciliEmirTuru => cmbEmirTuru.EditValue as string ?? EmirTuruPiyasa;

        private void KontrolleriEtkinlestir(bool etkin)
        {
            btnEmirVer.Enabled = etkin;
            btnAkis.Enabled = etkin;
        }

        private void HataYaz(string mesaj)
        {
            lblHata.Appearance.ForeColor = ZararRengi;
            lblHata.Text = mesaj;
        }

        private void BilgiYaz(string mesaj)
        {
            lblHata.Appearance.ForeColor = Color.DimGray;
            lblHata.Text = mesaj;
        }

        private void BasariYaz(string mesaj)
        {
            lblHata.Appearance.ForeColor = KarRengi;
            lblHata.Text = mesaj;
        }

        // ================= Renkler =================

        /// <summary>Pozitif değer yeşil, negatif kırmızı, sıfır varsayılan renk.</summary>
        private static Color? IsaretRengi(decimal deger) =>
            deger > 0 ? KarRengi : deger < 0 ? ZararRengi : null;

        private static void KarZararRenklendir(GridView gorunum, RowCellStyleEventArgs e, string kolon1, string? kolon2, string hamAlan)
        {
            if (e.Column.FieldName != kolon1 && e.Column.FieldName != kolon2)
                return;
            if (gorunum.GetRowCellValue(e.RowHandle, hamAlan) is decimal deger && IsaretRengi(deger) is { } renk)
                e.Appearance.ForeColor = renk;
        }

        /// <summary>Form kapanırken veritabanı bağlantısını ve HTTP istemcisini bırakır (Designer'daki Dispose çağırır).</summary>
        private void KaynaklariBirak()
        {
            _oturum?.Dispose();
            _http.Dispose();
        }
    }
}
