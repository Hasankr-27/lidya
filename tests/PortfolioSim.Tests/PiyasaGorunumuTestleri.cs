using PortfolioSim.Business.Gorunum;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Business.Sirket;
using PortfolioSim.Business.YapayZeka;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>
/// Sembolsüz tavsiye soruları ("Ne alayım?", "Bir hisse önerir misin?"): niyet ayrımı, piyasa görünümünün bağlama
/// eklenmesi, sembollü ve genel sorularda eskisi gibi davranılması ve eksik veride doğru etiketin üretilmesi.
/// İnternete çıkılmaz.
/// </summary>
public class PiyasaGorunumuTestleri
{
    private const string Talimat = "TALIMAT";
    private static readonly DateTime Simdi = new(2026, 12, 7, 15, 0, 0, DateTimeKind.Utc);

    private static Varlik Usdtry() => new("USDTRY", "ABD Doları", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY);

    /// <summary>Simdi'den <paramref name="gunOnce"/> gün önce, öğlen (UTC) bir günlük kayıt.</summary>
    private static FiyatKaydi Kayit(Varlik v, int gunOnce, decimal fiyat) =>
        new(v, fiyat, Simdi.Date.AddDays(-gunOnce).AddHours(12), FiyatKaydiTuru.Gunluk, FiyatKaynaklari.SimuleGecmis);

    /// <summary>30 günü kapsayan geçmiş: 29 gün önce <paramref name="ilk"/>, dün <paramref name="dun"/>.</summary>
    private static FiyatKaydi[] TamGecmis(Varlik v, decimal ilk, decimal dun) => [Kayit(v, 29, ilk), Kayit(v, 15, (ilk + dun) / 2), Kayit(v, 1, dun)];

    private static UcSonucu<AnalistGorunumu> Analist(int gucluAl, int al, int tut, int sat, int gucluSat) =>
        UcSonucu<AnalistGorunumu>.Tamam(new AnalistGorunumu(new DateOnly(2026, 12, 1), gucluAl, al, tut, sat, gucluSat, "Finnhub"));

    private static PiyasaBaglami Hesapla(IEnumerable<PiyasaGirdisi> girdiler, PortfoyOzeti? portfoy = null) =>
        PiyasaGorunumuUreticisi.Hesapla(girdiler, portfoy, portfoy is null ? null : "Simülasyon 1", Simdi);

    // ================= Niyet ayrımı =================

    [Theory]
    [InlineData("Ne alayım?")]
    [InlineData("Bir hisse önerir misin?")]
    [InlineData("Nereye yatırım yapayım?")]
    [InlineData("Hangisi iyi, hangisini alayım?")]
    [InlineData("Hangi hisseyi almalıyım?")]
    [InlineData("Bana tavsiye verir misin?")]
    [InlineData("Bugün öne çıkanlar")]
    [InlineData("Son 30 günde en çok hareket edenler")]
    public void Niyet_SembolsuzTavsiye_PiyasaNiyeti(string soru)
    {
        Assert.Empty(NiyetSiniflandirici.SembolleriBul(soru));
        Assert.Equal(SoruNiyeti.Piyasa, NiyetSiniflandirici.Siniflandir(soru));
    }

    [Theory]
    [InlineData("AAPL almamı önerir misin?")]
    [InlineData("Bana THYAO önerir misin?")]
    [InlineData("Doları alsam mı?")]
    public void Niyet_SembolluTavsiye_EskisiGibiVarlikNiyeti(string soru)
    {
        Assert.Equal(SoruNiyeti.Varlik, NiyetSiniflandirici.Siniflandir(soru));
    }

    [Theory]
    [InlineData("Limit emri nedir?")]
    [InlineData("Hangi emir türünü önerirsin?")]          // kavram sorusu: "öner" geçse de piyasa değil
    [InlineData("Limit mi stop mu, hangisi daha iyi?")]
    [InlineData("Komisyon nasıl hesaplanıyor?")]
    [InlineData("Yeni simülasyon nasıl açılır?")]
    public void Niyet_GenelBilgi_PiyasaNiyetiDegil(string soru)
    {
        Assert.Equal(SoruNiyeti.GenelBilgi, NiyetSiniflandirici.Siniflandir(soru));
    }

    [Theory]
    [InlineData("Hangi hisselerim zararda?")]
    [InlineData("Portföyümde hangisi en çok zararda?")]
    public void Niyet_KendiPortfoyuSorusu_PortfoyKalir(string soru)
    {
        Assert.Equal(SoruNiyeti.Portfoy, NiyetSiniflandirici.Siniflandir(soru));
    }

    // ================= AsistanServisi: hangi özet eklenir =================

    /// <summary>Kendisine gönderilen sistem talimatlarını kaydeden sahte servis.</summary>
    private sealed class KaydedenServis : IYapayZekaServisi
    {
        public string AktifKaynak => "Kaydeden";
        public List<string> Talimatlar { get; } = new();

        public Task<string> CevapUretAsync(string sistemTalimati, List<SohbetMesaji> gecmis, string kullaniciMesaji, CancellationToken iptal)
        {
            Talimatlar.Add(sistemTalimati);
            return Task.FromResult("tamam");
        }
    }

    private const string OrnekPiyasa = PiyasaGorunumuUreticisi.Baslik + " (örnek)";

    /// <summary>Üç özet kaynağının kaç kez çağrıldığını sayan asistan kurulumu.</summary>
    private sealed class Kurulum
    {
        public KaydedenServis Servis { get; } = new();
        public int PiyasaCagrisi;
        public int VarlikCagrisi;
        public int PortfoyCagrisi;
        public AsistanServisi Asistan { get; }

        public Kurulum(string? piyasaOzeti = OrnekPiyasa)
        {
            Asistan = new AsistanServisi(Servis, Talimat,
                portfoyOzetiKaynagi: _ => { PortfoyCagrisi++; return Task.FromResult<string?>(PortfoyOzetiUreticisi.Baslik + " (örnek)"); },
                varlikOzetiKaynagi: (istek, _) =>
                {
                    VarlikCagrisi++;
                    return Task.FromResult<VarlikDegerlendirmesi?>(new(istek.Sembol, $"{VarlikOzetiUreticisi.Baslik}: {istek.Sembol}"));
                },
                piyasaGorunumuKaynagi: _ => { PiyasaCagrisi++; return Task.FromResult(piyasaOzeti); });
        }
    }

    [Fact]
    public async Task SembolsuzTavsiye_PiyasaOzetiniTetikler()
    {
        var k = new Kurulum();

        var cevap = await k.Asistan.SorAsync("Bir hisse önerir misin?");

        Assert.Equal(1, k.PiyasaCagrisi);
        Assert.Equal(0, k.VarlikCagrisi);
        Assert.Contains(OrnekPiyasa, Assert.Single(k.Servis.Talimatlar));
        Assert.True(cevap.PiyasaVerisiKullanildi);
        Assert.Equal(SoruNiyeti.Piyasa, k.Asistan.SonNiyet);
    }

    [Fact]
    public async Task SembolluSoru_EskisiGibiVarlikOzetiniTetikler_PiyasaOzetiniDegil()
    {
        var k = new Kurulum();

        var cevap = await k.Asistan.SorAsync("AAPL almamı önerir misin?");

        Assert.Equal(1, k.VarlikCagrisi);
        Assert.Equal(0, k.PiyasaCagrisi);
        string talimat = Assert.Single(k.Servis.Talimatlar);
        Assert.Contains($"{VarlikOzetiUreticisi.Baslik}: AAPL", talimat);
        Assert.DoesNotContain(PiyasaGorunumuUreticisi.Baslik, talimat);
        Assert.False(cevap.PiyasaVerisiKullanildi);
    }

    [Fact]
    public async Task GenelBilgiSorusu_HicbirOzetEklenmez()
    {
        var k = new Kurulum();

        var cevap = await k.Asistan.SorAsync("Limit emri nedir?");

        Assert.Equal(0, k.PiyasaCagrisi + k.VarlikCagrisi + k.PortfoyCagrisi);
        Assert.Equal(Talimat, Assert.Single(k.Servis.Talimatlar));   // talimata hiçbir şey eklenmedi
        Assert.False(cevap.PiyasaVerisiKullanildi);
        Assert.False(cevap.PortfoyVerisiKullanildi);
    }

    [Fact]
    public async Task PiyasaOzetiAlinamazsa_SayiVermemesiIcinNotEklenir()
    {
        var k = new Kurulum(piyasaOzeti: null);

        var cevap = await k.Asistan.SorAsync("Ne alayım?");

        Assert.Contains(AsistanServisi.PiyasaOzetYokNotu, Assert.Single(k.Servis.Talimatlar));
        Assert.False(cevap.PiyasaVerisiKullanildi);
        Assert.NotNull(k.Asistan.SonOzetHatasi);
    }

    [Fact]
    public async Task CevrimdisiYedek_PiyasaGorunumunuAktarir_VeVarlikSorar()
    {
        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), Talimat, piyasaGorunumuKaynagi: _ => Task.FromResult<string?>(OrnekPiyasa));

        var cevap = await asistan.SorAsync("Bir hisse önerir misin?");

        Assert.StartsWith(SahteYapayZekaServisi.TavsiyeCumlesi, cevap.Metin);   // tek kısa ret cümlesi
        Assert.Contains(OrnekPiyasa, cevap.Metin);
        Assert.EndsWith(SahteYapayZekaServisi.IncelemeSorusu, cevap.Metin);
    }

    [Fact]
    public void SistemTalimati_VeriBasliklariniIcermez()
    {
        // Yedek, veri bölümünü bu başlıklarla bulur; talimatta geçerlerse talimatın kendisi veri sanılır.
        string talimat = SistemTalimati.Olustur(0.001m);

        Assert.DoesNotContain(PiyasaGorunumuUreticisi.Baslik, talimat);
        Assert.DoesNotContain(PortfoyOzetiUreticisi.Baslik, talimat);
        Assert.DoesNotContain(VarlikOzetiUreticisi.Baslik, talimat);
        Assert.Contains("hangi varlığı ayrıntılı incelemek istediğini sor", talimat);
    }

    // ================= Hesap: sıralamalar =================

    [Fact]
    public void Siralamalar_YalnizcaYukselenVeDusenler_EnFazlaUc()
    {
        var varliklar = new (string Sembol, decimal Dun, decimal Bugun)[]
        {
            ("A1", 100, 105), ("A2", 100, 102), ("A3", 100, 110), ("A4", 100, 101),   // yükselenler
            ("D1", 100, 95), ("D2", 100, 99),                                         // düşenler
            ("S1", 100, 100),                                                         // değişmeyen
        };
        var girdiler = varliklar.Select(x =>
        {
            var v = new Varlik(x.Sembol, x.Sembol, VarlikTuru.Hisse, Piyasa.BIST, ParaBirimi.TRY);
            return new PiyasaGirdisi(v, x.Bugun, TamGecmis(v, ilk: x.Dun, dun: x.Dun));
        });

        var b = Hesapla(girdiler);

        Assert.Equal(new[] { "A3", "A1", "A2" }, b.BugunYukselenler.Select(h => h.Sembol));   // büyükten küçüğe, en fazla 3
        Assert.Equal(new[] { "D1", "D2" }, b.BugunDusenler.Select(h => h.Sembol));            // yalnızca düşenler
        Assert.Equal(10.0m, b.BugunYukselenler[0].DegisimYuzdesi);
        Assert.DoesNotContain(b.BugunYukselenler.Concat(b.BugunDusenler), h => h.Sembol == "S1");
        Assert.Equal(new[] { "A3", "A1", "A2" }, b.DonemYukselenler.Select(h => h.Sembol));
    }

    [Fact]
    public void HepsiDustuyse_YukselenListesiBos_MetindeAcikcaYazar()
    {
        var thyao = Ornek.Thyao();
        var b = Hesapla([new PiyasaGirdisi(thyao, 90m, TamGecmis(thyao, ilk: 100, dun: 100))]);

        string metin = PiyasaGorunumuUreticisi.MetneCevir(b);

        Assert.Empty(b.BugunYukselenler);
        Assert.Contains("Bugün en çok yükselen: bugün yükselen varlık yok", metin);
        Assert.Contains("Bugün en çok düşen: THYAO %-10,0", metin);
    }

    // ================= Eksik veri etiketleri =================

    [Fact]
    public void KisaGecmis_30GunVeriEksik_SiralamayaAlinmaz()
    {
        var aapl = Ornek.Aapl();   // ABD hisselerinde çoğu zaman yalnızca birkaç günlük geçmiş olur
        var b = Hesapla([new PiyasaGirdisi(aapl, 200m, [Kayit(aapl, 3, 190m), Kayit(aapl, 1, 195m)], Analist(10, 20, 5, 1, 0))]);

        var satir = Assert.Single(b.Varliklar);
        Assert.Null(satir.Donem);
        Assert.Contains("30 günü kapsamıyor", satir.DonemEksik);
        Assert.Empty(b.DonemYukselenler);
        Assert.NotNull(satir.GunlukDegisimYuzdesi);   // günlük değişim yine hesaplanır

        string metin = PiyasaGorunumuUreticisi.MetneCevir(b);
        Assert.Contains("30 gün veri eksik (geçmiş yalnızca", metin);
        Assert.Contains("30 günlük sıralamaya alınmayanlar (geçmiş eksik): AAPL", metin);
        Assert.Contains("Son 30 günde en çok yükselen: hesaplanamadı", metin);
    }

    [Fact]
    public void GecmisHicYok_GunlukVe30GunVeriYok()
    {
        var thyao = Ornek.Thyao();
        var satir = Assert.Single(Hesapla([new PiyasaGirdisi(thyao, 300m, [])]).Varliklar);

        Assert.Null(satir.GunlukDegisimYuzdesi);
        Assert.Equal("önceki güne ait fiyat kaydı yok", satir.GunlukEksik);
        Assert.Equal("uygulamada fiyat geçmişi yok", satir.DonemEksik);
    }

    [Fact]
    public void OncekiKapanisCokEski_GunlukDegisimHesaplanmaz()
    {
        var thyao = Ornek.Thyao();
        var satir = Assert.Single(Hesapla([new PiyasaGirdisi(thyao, 300m, [Kayit(thyao, 10, 280m)])]).Varliklar);

        Assert.Null(satir.GunlukDegisimYuzdesi);
        Assert.Contains("önceki kapanış bilinmiyor", satir.GunlukEksik);
    }

    [Fact]
    public void FiyatAlinamadi_SatirdaYazar_SayiUydurulmaz()
    {
        var thyao = Ornek.Thyao();
        var b = Hesapla([new PiyasaGirdisi(thyao, null, TamGecmis(thyao, 100, 100))]);

        var satir = Assert.Single(b.Varliklar);
        Assert.Null(satir.GunlukDegisimYuzdesi);
        Assert.Null(satir.Donem);
        Assert.Contains("THYAO (Türk Hava Yolları, BIST): güncel fiyat alınamadı", PiyasaGorunumuUreticisi.MetneCevir(b));
    }

    // ================= Analist =================

    public static TheoryData<UcSonucu<AnalistGorunumu>?, string> AnalistEksikleri => new()
    {
        { null, "şirket verisi kaynağı yok" },
        { UcSonucu<AnalistGorunumu>.Alinamadi("Finnhub HTTP 429"), "bu veriye ulaşılamadı (Finnhub HTTP 429)" },
        { UcSonucu<AnalistGorunumu>.Kapali("HTTP 403"), FinnhubSirketVerisiKaynagi.PlandaKapaliMetni },
        { Analist(0, 0, 0, 0, 0), "analist sayısı yok" },
    };

    [Theory]
    [MemberData(nameof(AnalistEksikleri))]
    public void AbdHissesi_AnalistEksikse_NedeniYazilir(UcSonucu<AnalistGorunumu>? sonuc, string beklenen)
    {
        var aapl = Ornek.Aapl();
        var satir = Assert.Single(Hesapla([new PiyasaGirdisi(aapl, 200m, [], sonuc)]).Varliklar);

        Assert.Null(satir.Analist);
        Assert.Contains(beklenen, satir.AnalistEksik);
    }

    [Theory]
    [InlineData(10, 20, 5, 1, 0, AnalistEgilimi.Olumlu, "Olumlu")]
    [InlineData(0, 2, 10, 2, 0, AnalistEgilimi.Karisik, "Karışık")]
    [InlineData(0, 1, 2, 5, 3, AnalistEgilimi.Olumsuz, "Olumsuz")]
    public void AbdHissesi_AnalistEtiketiVeHamSayilarKaynakVeTarihle(int ga, int a, int t, int s, int gs, AnalistEgilimi egilim, string etiket)
    {
        var aapl = Ornek.Aapl();
        var b = Hesapla([new PiyasaGirdisi(aapl, 200m, [], Analist(ga, a, t, s, gs))]);

        Assert.Equal(egilim, Assert.Single(b.Varliklar).Analist!.Egilim);
        Assert.Contains($"analist: {etiket} (güçlü al {ga}, al {a}, tut {t}, sat {s}, güçlü sat {gs}; " +
                        $"toplam {ga + a + t + s + gs} analist; Finnhub, 01.12.2026 dönemi)", PiyasaGorunumuUreticisi.MetneCevir(b));
    }

    [Fact]
    public void BistVeDoviz_AnalistKaynakYok_SatirdaAnalistYazmaz()
    {
        var thyao = Ornek.Thyao();
        var usd = Usdtry();
        var b = Hesapla([new PiyasaGirdisi(thyao, 300m, []), new PiyasaGirdisi(usd, 42m, [])]);

        Assert.All(b.Varliklar, v => Assert.Equal(PiyasaGorunumuUreticisi.AnalistYalnizcaAbd, v.AnalistEksik));
        string metin = PiyasaGorunumuUreticisi.MetneCevir(b);
        var satirlar = metin.Split(Environment.NewLine);
        Assert.DoesNotContain("analist", satirlar.Single(l => l.StartsWith("- THYAO")));   // satır kısa kalır
        Assert.DoesNotContain("analist", satirlar.Single(l => l.StartsWith("- USDTRY")));
        Assert.Contains("BIST ve dövizde bu veri için kaynak yok", metin);
    }

    // ================= Kullanıcının durumu =================

    [Fact]
    public void KullaniciDurumu_NakitOraniVePozisyonlar()
    {
        var portfoy = new PortfoyOzeti(ParaBirimi.TRY, 6000m,
            [
                new PozisyonDegeri("AAPL", 1m, 75m, ParaBirimi.USD, 3000m, 3000m, 3000m, 0m, 0m),
                new PozisyonDegeri("THYAO", 3m, 333.33m, ParaBirimi.TRY, 333.33m, 1000m, 1000m, 0m, 0m),
            ],
            4000m, 4000m, 0m);

        var b = Hesapla([], portfoy);
        string metin = PiyasaGorunumuUreticisi.MetneCevir(b);

        Assert.Equal(60.0m, b.Kullanici!.NakitOrani);
        Assert.Equal(new[] { "AAPL", "THYAO" }, b.Kullanici.Pozisyonlar.Select(p => p.Sembol));
        Assert.Contains("nakit oranı %60,0", metin);
        Assert.Contains("pozisyonu olan varlıklar (portföydeki payı): AAPL %30,0, THYAO %10,0", metin);
    }

    [Fact]
    public void AktifSimulasyonYok_KullaniciDurumuBilinmiyor()
    {
        string metin = PiyasaGorunumuUreticisi.MetneCevir(Hesapla([]));

        Assert.Contains("Kullanıcının durumu: bilinmiyor (aktif simülasyon yok).", metin);
        Assert.StartsWith(PiyasaGorunumuUreticisi.Baslik, metin);
    }
}
