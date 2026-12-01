using System.Globalization;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Business.Motor;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;
using PortfolioSim.UI.Sunum;

namespace PortfolioSim.UI
{
    /// <summary>
    /// Ana pencere. İş mantığı içermez: veriyi Business katmanından alır, Sunum dönüştürücüsüyle
    /// satırlara çevirip grid'lere bağlar; emir formundan gelen girdiyi doğrulayıp servise iletir.
    ///
    /// Donmama kuralı: veritabanı ve fiyat işleri Task.Run ile arka planda yapılır, "await" sonrası
    /// UI thread'ine dönülür ve kontroller SADECE orada güncellenir. Arka plan kodu hiçbir kontrole dokunmaz.
    /// </summary>
    public partial class AnaForm : XtraForm
    {
        private const string EmirTuruPiyasa = "Piyasa";
        private const string EmirTuruLimit = "Limit";
        private const string EmirTuruStop = "Stop";

        private const string DemoHesapAdi = "Demo Hesap";
        /// <summary>Yeni hesap açılırken diyalogda önerilen başlangıç bakiyesi (kullanıcı değiştirebilir).</summary>
        private const decimal OnerilenBaslangicBakiyesi = 100_000m;

        private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        private static readonly Color KarRengi = Color.SeaGreen;
        private static readonly Color ZararRengi = Color.Firebrick;

        // ---- Business katmanı nesneleri (ConsoleDemo ile aynı kurulum) ----
        // Kaynakların kurulumu Business katmanında (VeriKaynaklari): ABD → Finnhub, Döviz → TCMB, BIST → simülasyon.
        // Gerçek kaynaklarda gün içi hareket simüle edilir; hata olursa o varlık simülasyona düşer.
        private readonly HttpClient _http = new();
        private readonly SimuleFiyatSaglayici _piyasa = new(oynaklik: 0.005m);   // her adımda en fazla ±%0,5
        private readonly GunlukKurServisiTemel _gunlukKur;
        private readonly YedekliKurServisi _kurServisi;
        private readonly BilesikFiyatSaglayici _fiyatlar;
        private readonly EmirMotoru _motor;
        private readonly PortfoyHesaplayici _hesaplayici;

        /// <summary>Veritabanı oturumu; form açılınca kurulur, kapanınca bırakılır.</summary>
        private PortfoySimOturumu? _oturum;
        private int _hesapId;
        private ParaBirimi _hesapParaBirimi = ParaBirimi.TRY;

        /// <summary>
        /// Veritabanı bağlamı (DbContext) aynı anda iki iş tarafından kullanılamaz. Açılış, fiyat akışı turu ve
        /// emir verme bu kilidi alır; böylece biri bitmeden diğeri başlamaz.
        /// </summary>
        private readonly SemaphoreSlim _kilit = new(1, 1);

        // Varlıklar sekmesindeki "Değişim" kolonu için: son ve bir önceki akış turundaki fiyatlar.
        private readonly Dictionary<string, decimal> _sonFiyatlar = new();
        private readonly Dictionary<string, decimal> _oncekiFiyatlar = new();

        /// <summary>Veritabanı dosyası exe'nin yanında durur; uygulama nereden başlatılırsa başlatılsın aynı dosya kullanılır.</summary>
        private static string VeritabaniYolu => Path.Combine(AppContext.BaseDirectory, "portfoysim.db");

        /// <summary>Arka planda hazırlanıp UI thread'inde ekrana basılan veri paketi.</summary>
        private sealed record EkranVerisi(
            PortfoyOzeti Ozet,
            List<PozisyonSatiri> Pozisyonlar,
            List<EmirSatiri> Emirler,
            List<VarlikSatiri> Varliklar,
            int BekleyenEmirSayisi,
            string KaynakMetni,
            string KaynakAyrintisi);

        public AnaForm()
        {
            InitializeComponent();

            var kaynaklar = VeriKaynaklari.Kur(_http, _piyasa, VeritabaniKurOnbellegi.DosyaIle(VeritabaniYolu),
                FinnhubFiyatSaglayici.AnahtariOku());   // anahtar yoksa ABD hisseleri sessizce simülasyondan gelir
            _gunlukKur = kaynaklar.GunlukKur;
            _kurServisi = kaynaklar.KurServisi;
            _fiyatlar = kaynaklar.Fiyatlar;
            _motor = new EmirMotoru(_fiyatlar, _kurServisi, komisyonOrani: 0.001m);   // binde 1 komisyon
            _hesaplayici = new PortfoyHesaplayici(_fiyatlar, _kurServisi);

            cmbEmirTuru.SelectedIndexChanged += (_, _) => FiyatAlaniniAyarla();
            FiyatAlaniniAyarla();
            lueVarlik.EditValueChanged += (_, _) => SeciliFiyatiGoster();

            // Kâr yeşil, zarar kırmızı (grid hücrelerinde).
            gvPortfoy.RowCellStyle += (_, e) => KarZararRenklendir(gvPortfoy, e, "KarZarar", "KarZararYuzdesi", hamAlan: "KarZararSayi");
            gvVarliklar.RowCellStyle += (_, e) => KarZararRenklendir(gvVarliklar, e, "Degisim", null, hamAlan: "DegisimSayi");

            btnEmirVer.Click += async (_, _) => await EmirVerAsync();
            btnAkis.Click += (_, _) => AkisiAcKapat();
            btnParaYatir.Click += async (_, _) => await ParaIslemiAsync(yatir: true);
            btnParaCek.Click += async (_, _) => await ParaIslemiAsync(yatir: false);
            tmrAkis.Tick += async (_, _) => await AkisTuruAsync();
            FormClosing += (_, _) => tmrAkis.Stop();

            Shown += async (_, _) => await AcilistaYukleAsync();
        }

        // ================= Açılış =================

        /// <summary>
        /// Veritabanını hazırlar (migration + varlık kataloğu), günlük kurları yükler, hesap yoksa demo hesap açar.
        /// Form önce görünür, veri arkadan gelir.
        /// </summary>
        private async Task AcilistaYukleAsync()
        {
            KontrolleriEtkinlestir(false);
            BilgiYaz("Veritabanı hazırlanıyor...");

            await _kilit.WaitAsync();
            try
            {
                var (hesap, kurUyarisi) = await Task.Run(async () =>
                {
                    _oturum = PortfoySimOturumu.DosyaIleAc(_motor, VeritabaniYolu);

                    string? uyari = null;
                    try
                    {
                        await _gunlukKur.KurlariGetirAsync();   // açılışta bir istek, sonra saatte bir tazelenir
                    }
                    catch (PortfoySimException ex)
                    {
                        // Uygulama çalışmaya devam eder: döviz ve çeviriler simülasyondan gelir.
                        uyari = $"Gerçek kur alınamadı, döviz fiyatları simülasyondan gelecek. ({ex.Message})";
                    }

                    return (_oturum.Hesaplar.Listele().FirstOrDefault(), uyari);
                });

                // Hesap yoksa yeni hesap aç: başlangıç bakiyesi kullanıcıya sorulur (diyalog UI thread'inde).
                if (hesap is null)
                {
                    decimal baslangic = BaslangicBakiyesiSor();
                    var oturum = _oturum!;
                    hesap = await Task.Run(() =>
                    {
                        var h = oturum.Hesaplar.Olustur(DemoHesapAdi);   // varsayılan para birimi TRY
                        oturum.Hesaplar.ParaYatir(h.Id, baslangic);
                        return oturum.Hesaplar.Getir(h.Id);
                    });
                }

                _hesapId = hesap.Id;
                _hesapParaBirimi = hesap.ParaBirimi;
                Text = $"PortfolioSim — Portföy ve Emir Simülatörü  [{hesap.Ad}, {hesap.ParaBirimi}]";

                await TumunuYenileAsync();
                BilgiYaz(kurUyarisi ?? "Hazır. Emir verebilir veya fiyat akışını başlatabilirsiniz.");
                KontrolleriEtkinlestir(true);
            }
            catch (Exception ex)
            {
                // Veritabanı açılamazsa uygulama çökmesin; kullanıcı nedenini görsün.
                HataYaz($"Uygulama başlatılamadı: {ex.Message}");
            }
            finally
            {
                _kilit.Release();
            }
        }

        /// <summary>
        /// İlk açılışta yeni hesabın başlangıç bakiyesini sorar. Kullanıcı vazgeçerse önerilen tutarla açılır
        /// (hesapsız çalışmak anlamsız; bakiye sonradan "Para yatır/çek" ile değiştirilebilir).
        /// </summary>
        private decimal BaslangicBakiyesiSor()
        {
            using var diyalog = new TutarDiyalogu(
                "Yeni hesap",
                "Hoş geldiniz! Sanal hesabınız açılacak. Başlangıç bakiyesini TRY olarak girin (gerçek para değildir).",
                "Başlangıç bakiyesi",
                onerilen: OnerilenBaslangicBakiyesi,
                onayMetni: "Hesabı aç");

            return diyalog.ShowDialog(this) == DialogResult.OK ? diyalog.Tutar : OnerilenBaslangicBakiyesi;
        }

        // ================= Para yatırma / çekme =================

        /// <summary>
        /// Tutar diyaloğunu açar, geçerli tutarı Business katmanına iletir (HesapServisi.ParaYatir/ParaCek →
        /// Hesap.ParaYatir/ParaCek, veritabanına yazılır) ve ekranı tazeler. Biçim hataları diyalogda,
        /// iş kuralı hataları (örn. bakiye yetersiz) hata etiketinde gösterilir.
        /// </summary>
        private async Task ParaIslemiAsync(bool yatir)
        {
            if (_oturum is null)
                return;

            string islem = yatir ? "Para yatır" : "Para çek";
            decimal tutar;
            using (var diyalog = new TutarDiyalogu(
                       islem,
                       yatir
                           ? $"Hesabınıza yatırılacak tutarı {_hesapParaBirimi} olarak girin."
                           : $"Hesabınızdan çekilecek tutarı {_hesapParaBirimi} olarak girin. Mevcut nakit: {lblNakit.Text}",
                       yatir ? "Yatırılacak tutar" : "Çekilecek tutar",
                       onayMetni: yatir ? "Yatır" : "Çek"))
            {
                if (diyalog.ShowDialog(this) != DialogResult.OK)
                    return;
                tutar = diyalog.Tutar;
            }

            KontrolleriEtkinlestir(false);
            await _kilit.WaitAsync();
            try
            {
                var oturum = _oturum;
                await Task.Run(() =>
                {
                    if (yatir)
                        oturum.Hesaplar.ParaYatir(_hesapId, tutar);
                    else
                        oturum.Hesaplar.ParaCek(_hesapId, tutar);
                });

                await TumunuYenileAsync();
                BasariYaz($"{SatirDonusturucu.Para(tutar, _hesapParaBirimi)} {(yatir ? "yatırıldı" : "çekildi")}.");
            }
            catch (Exception ex)
            {
                HataYaz(KullaniciMesaji(ex));
            }
            finally
            {
                _kilit.Release();
                KontrolleriEtkinlestir(true);
            }
        }

        // ================= Canlı fiyat akışı =================

        private void AkisiAcKapat()
        {
            tmrAkis.Enabled = !tmrAkis.Enabled;
            btnAkis.Text = tmrAkis.Enabled ? "Fiyat akışını durdur" : "Fiyat akışını başlat";
        }

        /// <summary>
        /// Her 3 saniyede bir: piyasayı bir adım ilerletir, bekleyen emirleri yeni fiyatlarla işler, ekranı tazeler.
        /// Önceki tur (veya bir emir işlemi) henüz bitmediyse bu tur atlanır; turlar üst üste binmez.
        /// </summary>
        private async Task AkisTuruAsync()
        {
            if (_oturum is null || !_kilit.Wait(0))
                return;

            try
            {
                var oturum = _oturum;
                var sonuclar = await Task.Run(async () =>
                {
                    foreach (var (sembol, fiyat) in _sonFiyatlar)
                        _oncekiFiyatlar[sembol] = fiyat;

                    _piyasa.AdimIlerle();
                    return await oturum.Emirler.BekleyenleriIsleAsync();
                });

                if (IsDisposed)
                    return;   // tur sürerken pencere kapandıysa

                SonuclariBildir(sonuclar, verilenEmir: null);
                await TumunuYenileAsync();
            }
            catch (Exception ex)
            {
                // Bir turdaki hata akışı ve uygulamayı durdurmasın; mesaj gösterilir, sonraki turda tekrar denenir.
                if (!IsDisposed)
                    HataYaz(KullaniciMesaji(ex));
            }
            finally
            {
                _kilit.Release();
            }
        }

        // ================= Emir verme =================

        /// <summary>
        /// Girdileri doğrular, emri kaydeder ve bekleyen emirleri hemen bir kez işler
        /// (piyasa emri akış kapalıyken de anında gerçekleşsin diye). Hatalar hata etiketinde gösterilir.
        /// </summary>
        private async Task EmirVerAsync()
        {
            if (_oturum is null)
                return;

            // 1) Biçim doğrulaması (arayüz seviyesi): alanlar dolu mu, sayı mı?
            //    İş kuralları (adet > 0, hissede tam adet, bakiye yeterli mi...) Domain/Business'ta kontrol edilir.
            if (!GirdileriOku(out var girdi, out string? hata))
            {
                HataYaz(hata!);
                return;
            }

            KontrolleriEtkinlestir(false);
            await _kilit.WaitAsync();
            try
            {
                var oturum = _oturum;
                var (emir, sonuclar) = await Task.Run(async () =>
                {
                    var hesap = oturum.Hesaplar.Getir(_hesapId);
                    var varlik = oturum.Varliklar.SembolIleGetir(girdi.Sembol);

                    // Emir türüne göre doğru alt sınıf (çok biçimlilik); doğrulama emrin constructor'ında.
                    Emir yeni = girdi.Tur switch
                    {
                        EmirTuruLimit => new LimitEmri(hesap, varlik, girdi.Yon, girdi.Adet, girdi.Fiyat!.Value),
                        EmirTuruStop => new StopEmri(hesap, varlik, girdi.Yon, girdi.Adet, girdi.Fiyat!.Value),
                        _ => new PiyasaEmri(hesap, varlik, girdi.Yon, girdi.Adet),
                    };
                    oturum.Emirler.EmirVer(yeni);

                    return (yeni, await oturum.Emirler.BekleyenleriIsleAsync());
                });

                SonuclariBildir(sonuclar, verilenEmir: emir);
                await TumunuYenileAsync();
            }
            catch (Exception ex)
            {
                HataYaz(KullaniciMesaji(ex));
            }
            finally
            {
                _kilit.Release();
                KontrolleriEtkinlestir(true);
            }
        }

        private sealed record EmirGirdisi(string Sembol, EmirYonu Yon, string Tur, decimal Adet, decimal? Fiyat);

        /// <summary>Formdaki alanları okur. Eksik veya sayı olmayan girdide false ve anlaşılır bir mesaj döner.</summary>
        private bool GirdileriOku(out EmirGirdisi girdi, out string? hata)
        {
            girdi = null!;
            hata = null;

            if (lueVarlik.EditValue is not string sembol || sembol.Length == 0)
            {
                hata = "Lütfen bir varlık seçin.";
                lueVarlik.Focus();
                return false;
            }

            var yon = rgYon.EditValue is EmirYonu y ? y : EmirYonu.Al;
            string tur = SeciliEmirTuru;

            if (!GirdiOkuyucu.SayiOku(txtAdet.Text, "Adet", out decimal adet, out hata))
            {
                txtAdet.Focus();
                return false;
            }

            decimal? fiyat = null;
            if (tur != EmirTuruPiyasa)
            {
                if (!GirdiOkuyucu.SayiOku(txtFiyat.Text, $"{tur} fiyatı", out decimal f, out hata))
                {
                    txtFiyat.Focus();
                    return false;
                }
                fiyat = f;
            }

            girdi = new EmirGirdisi(sembol, yon, tur, adet, fiyat);
            return true;
        }

        /// <summary>
        /// Motorun işleme sonuçlarını hata/bilgi etiketine yazar. Motor, bakiye veya pozisyon yetmeyen emri
        /// exception fırlatmak yerine İPTAL eder ve nedenini sonuçta döner; kullanıcı bunu burada görür.
        /// </summary>
        private void SonuclariBildir(IReadOnlyList<IsleyisSonucu> sonuclar, Emir? verilenEmir)
        {
            // Az önce verilen emrin sonucu öncelikli; yoksa bu turda bir şey olan son emir.
            var sonuc = sonuclar.FirstOrDefault(s => ReferenceEquals(s.Emir, verilenEmir))
                        ?? sonuclar.LastOrDefault(s => s.Durum is IsleyisDurumu.Gerceklesti or IsleyisDurumu.IptalEdildi);

            if (sonuc is null)
            {
                if (verilenEmir is not null)
                    BilgiYaz($"Emir kaydedildi (No {verilenEmir.Id}).");
                return;
            }

            var emir = sonuc.Emir;
            string ozet = $"{emir.Varlik.Sembol} {(emir.Yon == EmirYonu.Al ? "alış" : "satış")} ({SatirDonusturucu.TurAdi(emir)}, No {emir.Id})";

            switch (sonuc.Durum)
            {
                case IsleyisDurumu.Gerceklesti when sonuc.Islem is { } islem:
                    BasariYaz($"{ozet} gerçekleşti: {SatirDonusturucu.Adet(islem.Adet, emir.Varlik.Tur)} adet @ " +
                              $"{SatirDonusturucu.Fiyat(islem.Fiyat, emir.Varlik)}.");
                    break;
                case IsleyisDurumu.IptalEdildi:
                    HataYaz($"{ozet} reddedildi ve iptal edildi. {sonuc.HataMesaji}");
                    break;
                case IsleyisDurumu.Islenemedi:
                    HataYaz($"{ozet} şu an işlenemedi, sonraki turda tekrar denenecek. {sonuc.HataMesaji}");
                    break;
                case IsleyisDurumu.Bekliyor:
                    BilgiYaz($"{ozet} kaydedildi; koşul sağlanınca gerçekleşecek. Fiyat akışını başlatmayı unutmayın.");
                    break;
            }
        }

        /// <summary>Exception'ı kullanıcıya gösterilecek Türkçe, anlaşılır bir mesaja çevirir.</summary>
        private static string KullaniciMesaji(Exception ex) => ex switch
        {
            YetersizBakiyeException b =>
                $"Bakiye yetersiz. Hesapta {SatirDonusturucu.Para(b.MevcutBakiye, b.ParaBirimi)} var, " +
                $"bu emir için {SatirDonusturucu.Para(b.GerekenTutar, b.ParaBirimi)} gerekiyor.",
            YetersizPozisyonException p =>
                $"Elinizde yeterli {p.Sembol} yok. Eldeki adet: {p.MevcutAdet.ToString("0.####", Tr)}, " +
                $"satılmak istenen: {p.IstenenAdet.ToString("0.####", Tr)}.",
            GecersizEmirException g => $"Geçersiz emir: {g.Message}",
            PortfoySimException d => d.Message,   // diğer kendi hatalarımız zaten Türkçe ve açıklayıcı
            _ => $"Beklenmeyen bir hata oluştu: {ex.Message}",
        };

        // ================= Ekranı tazeleme =================

        /// <summary>
        /// Veriyi arka planda hazırlar, sonra UI thread'inde özet etiketlerini, üç grid'i ve kaynak bilgisini doldurur.
        /// Çağıran taraf _kilit'i tutuyor olmalıdır.
        /// </summary>
        private async Task TumunuYenileAsync()
        {
            if (_oturum is null)
                return;

            var oturum = _oturum;
            var veri = await Task.Run(() => EkranVerisiHazirlaAsync(oturum));

            // Buradan sonrası UI thread'inde.
            if (IsDisposed)
                return;

            Bagla(gridPortfoy, gvPortfoy, veri.Pozisyonlar);
            Bagla(gridEmirler, gvEmirler, veri.Emirler);
            Bagla(gridVarliklar, gvVarliklar, veri.Varliklar);
            if (!lueVarlik.IsPopupOpen)
                lueVarlik.Properties.DataSource = veri.Varliklar;

            OzetiGoster(veri.Ozet, veri.BekleyenEmirSayisi);
            SeciliFiyatiGoster();
            lblKaynak.Text = veri.KaynakMetni;
            lblKaynak.ToolTip = veri.KaynakAyrintisi;
        }

        /// <summary>Arka planda çalışır: Business katmanından veriyi alıp satırlara çevirir. Kontrollere DOKUNMAZ.</summary>
        private async Task<EkranVerisi> EkranVerisiHazirlaAsync(PortfoySimOturumu oturum)
        {
            var hesap = oturum.Hesaplar.Getir(_hesapId);
            var ozet = await _hesaplayici.HesaplaAsync(hesap);

            // Portföy
            var pozisyonVarliklari = hesap.Pozisyonlar.ToDictionary(p => p.Varlik.Sembol, p => p.Varlik);
            var pozisyonSatirlari = ozet.Pozisyonlar
                .Select(d => SatirDonusturucu.PozisyonaCevir(d, pozisyonVarliklari[d.Sembol], ozet.ParaBirimi))
                .ToList();

            // Emirler (gerçekleşenlerin fiyatı ve tutarı işlem kaydından)
            var islemler = oturum.Islemler.HesabinIslemleri(_hesapId).ToDictionary(i => i.EmirId);
            var emirler = oturum.Emirler.HesabinEmirleri(_hesapId);
            var emirSatirlari = emirler
                .Select(e => SatirDonusturucu.EmreCevir(e, islemler.GetValueOrDefault(e.Id), hesap.ParaBirimi))
                .ToList();

            // Varlıklar ve güncel fiyatları
            var varliklar = oturum.Varliklar.Listele();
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

            var (kaynakMetni, kaynakAyrintisi) = KaynakBilgisi(varliklar);

            return new EkranVerisi(ozet, pozisyonSatirlari, emirSatirlari, varlikSatirlari,
                emirler.Count(e => e.Durum == EmirDurumu.Bekliyor), kaynakMetni, kaynakAyrintisi);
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

        /// <summary>Alt çubuk metni: her piyasanın fiyatı hangi kaynaktan geliyor, döviz kuru hangi güne ait.</summary>
        private (string Metin, string Ayrinti) KaynakBilgisi(IReadOnlyList<Varlik> varliklar)
        {
            // Aynı kaynağı kullanan piyasalar tek grupta: "ABD: Finnhub + ... | BIST: Simülasyon | Döviz: TCMB + ..."
            var parcalar = varliklar
                .GroupBy(v => v.Piyasa)
                .Select(g => (Piyasa: SatirDonusturucu.PiyasaAdi(g.Key),
                              Kaynak: _fiyatlar.KullanilanKaynaklar.GetValueOrDefault(g.First().Sembol) ?? "—"))
                .GroupBy(p => p.Kaynak)
                .Select(g => $"{string.Join(", ", g.Select(p => p.Piyasa))}: {g.Key}");

            string kurTarihi = _gunlukKur.SonKurlar is { } kurlar
                ? $" ({kurlar.Kaynak} kuru {kurlar.KurTarihi:dd.MM.yyyy})"
                : "";

            string metin = "Kaynak — " + string.Join(" | ", parcalar) + kurTarihi;
            string ayrinti = metin + Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine, _fiyatlar.Gunluk.Concat(_kurServisi.Gunluk).TakeLast(15));
            return (metin, ayrinti);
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
            btnParaYatir.Enabled = etkin;
            btnParaCek.Enabled = etkin;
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
