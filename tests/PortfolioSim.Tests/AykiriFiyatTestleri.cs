using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Gunluk;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>
/// Aykırı fiyat koruması. Çıkış noktası gerçek bir olay: Finnhub bir an hata verdi, yedek simülasyon henüz gerçek fiyata
/// sabitlenmemişti ve AAPL için örnek başlangıç fiyatı 230 USD geldi (gerçek ~347 USD). Grafikte tek tick'lik çukur oluştu.
///   - normal hareket geçer;
///   - tek tick'lik aykırı fiyat reddedilir, son geçerli fiyat korunur, olay günlüğe yazılır;
///   - art arda aykırı fiyatlar gelse de kilitlenme olmaz (tutarlıysa yeni seviye kabul edilir, değilse istisna yok);
///   - veritabanındaki eski bozuk kayıtlar bakım adımıyla silinir, gerçek sıçramalara dokunulmaz.
/// </summary>
public class AykiriFiyatTestleri
{
    private static readonly DateTime T0 = new(2026, 12, 7, 16, 0, 0, DateTimeKind.Utc);

    private sealed class BellekGunlugu : IUygulamaGunlugu
    {
        public List<string> Satirlar { get; } = new();
        public void Yaz(string kaynak, string mesaj) => Satirlar.Add($"[{kaynak}] {mesaj}");
    }

    /// <summary>Önce başarılı olup sonra hata veren gerçek kaynak (Finnhub'ın bir an düşmesi gibi).</summary>
    private sealed class AcilirKapanirSaglayici : IFiyatSaglayici
    {
        public decimal Fiyat { get; set; }
        public bool Hatali { get; set; }
        public string KaynakAdi => "Gerçek";

        public Task<decimal> GuncelFiyatAlAsync(Varlik varlik) =>
            Hatali ? throw new HttpRequestException("zaman aşımı") : Task.FromResult(Fiyat);
    }

    // ================= Filtre =================

    [Fact]
    public void NormalHareket_Kabul()
    {
        var filtre = new AykiriFiyatFiltresi();

        foreach (var fiyat in new[] { 347.03m, 346.99m, 350m, 340m, 345.5m })
        {
            var karar = filtre.Degerlendir("AAPL", fiyat);
            Assert.True(karar.Kabul);
            Assert.Equal(fiyat, karar.Fiyat);
            Assert.Null(karar.Aciklama);   // normal hareket günlüğe yazılmaz
        }
    }

    [Fact]
    public void TekTickAykiriFiyat_Reddedilir_SonGecerliKorunur()
    {
        var filtre = new AykiriFiyatFiltresi();
        filtre.Degerlendir("AAPL", 347.03m);

        var karar = filtre.Degerlendir("AAPL", 230m);

        Assert.False(karar.Kabul);
        Assert.Equal(347.03m, karar.Fiyat);                 // ekrana/emir motoruna son geçerli fiyat gider
        Assert.Contains("aykırı fiyat 230", karar.Aciklama);
        Assert.Equal(347.03m, filtre.SonGecerli("AAPL"));

        Assert.True(filtre.Degerlendir("AAPL", 346.99m).Kabul);   // sonraki normal fiyat yine kabul
    }

    [Fact]
    public void ArtArdaTutarliAykirilar_YeniSeviyeKabulEdilir_Kilitlenmez()
    {
        var filtre = new AykiriFiyatFiltresi(new AykiriFiyatAyarlari(EsikOrani: 0.10m, OnaySayisi: 3));
        filtre.Degerlendir("X", 100m);

        Assert.False(filtre.Degerlendir("X", 150m).Kabul);
        Assert.False(filtre.Degerlendir("X", 151m).Kabul);
        var ucuncu = filtre.Degerlendir("X", 149m);

        Assert.True(ucuncu.Kabul);                        // gerçek sıçrama: üçüncü tutarlı fiyatta kabul
        Assert.Contains("yeni seviye", ucuncu.Aciklama);
        Assert.True(filtre.Degerlendir("X", 152m).Kabul); // artık yeni seviyeden devam
    }

    [Fact]
    public void ArtArdaTutarsizAykirilar_IstisnaYok_SonGecerliKalir_SonraNormaleDoner()
    {
        var filtre = new AykiriFiyatFiltresi();
        filtre.Degerlendir("X", 100m);

        // Bin tick boyunca birbirini de tutmayan saçma fiyatlar: hiçbiri kabul edilmez, hiçbiri hata fırlatmaz.
        for (int i = 0; i < 1000; i++)
        {
            var karar = filtre.Degerlendir("X", i % 2 == 0 ? 50m : 200m);
            Assert.False(karar.Kabul);
            Assert.Equal(100m, karar.Fiyat);
        }

        Assert.True(filtre.Degerlendir("X", 101m).Kabul);
    }

    [Fact]
    public void SifirVeNegatifFiyat_Reddedilir()
    {
        var filtre = new AykiriFiyatFiltresi();
        Assert.False(filtre.Degerlendir("X", 0m).Kabul);   // önceki yokken de
        filtre.Degerlendir("X", 100m);
        var karar = filtre.Degerlendir("X", -5m);
        Assert.False(karar.Kabul);
        Assert.Equal(100m, karar.Fiyat);
    }

    [Fact]
    public void Esik_Yapilandirilabilir()
    {
        var genis = new AykiriFiyatFiltresi(new AykiriFiyatAyarlari(EsikOrani: 0.40m));
        genis.Degerlendir("AAPL", 347m);
        Assert.True(genis.Degerlendir("AAPL", 230m).Kabul);   // %34 sapma, %40 eşiğin altında

        var dar = new AykiriFiyatFiltresi(new AykiriFiyatAyarlari(EsikOrani: 0.01m));
        dar.Degerlendir("AAPL", 347m);
        Assert.False(dar.Degerlendir("AAPL", 352m).Kabul);    // %1,4 sapma, %1 eşiğin üstünde
    }

    [Theory]
    [InlineData("0.15", 0.15)]
    [InlineData("0.5", 0.5)]
    [InlineData(null, 0.10)]
    [InlineData("abc", 0.10)]
    [InlineData("0", 0.10)]
    [InlineData("5", 0.10)]      // 1'den büyük oran geçersiz: varsayılan
    public void Esik_OrtamDegiskenindenOkunur_GecersizseVarsayilan(string? deger, double beklenen)
    {
        var ayarlar = AykiriFiyatAyarlari.OrtamdanOku(ad => ad == AykiriFiyatAyarlari.EsikOrtamDegiskeni ? deger : null);
        Assert.Equal((decimal)beklenen, ayarlar.EsikOrani);
    }

    [Fact]
    public void GecersizAyar_Reddedilir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AykiriFiyatFiltresi(new AykiriFiyatAyarlari(EsikOrani: 0m)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AykiriFiyatFiltresi(new AykiriFiyatAyarlari(OnaySayisi: 0)));
    }

    // ================= Fiyat sağlayıcı (canlı tick) =================

    [Fact]
    public async Task GercekKaynakDusunce_YedektekiOrnekFiyatKullanilmaz_SonGecerliDoner_Gunluge_Yazilir()
    {
        var aapl = Ornek.Aapl();
        var gercek = new AcilirKapanirSaglayici { Fiyat = 347.03m };
        var yedek = new SahteFiyatSaglayici();
        yedek.FiyatBelirle("AAPL", 230m);   // simülasyonun örnek başlangıç fiyatı
        var gunluk = new BellekGunlugu();
        var fiyatlar = new BilesikFiyatSaglayici(yedek, new AykiriFiyatFiltresi(), gunluk);
        fiyatlar.SaglayiciKaydet(Piyasa.ABD, gercek);

        Assert.Equal(347.03m, await fiyatlar.GuncelFiyatAlAsync(aapl));

        gercek.Hatali = true;
        Assert.Equal(347.03m, await fiyatlar.GuncelFiyatAlAsync(aapl));   // 230 değil

        Assert.Contains(fiyatlar.Uyarilar, u => u.Contains("aykırı fiyat 230"));
        Assert.Contains(gunluk.Satirlar, s => s.Contains("Gerçek hata verdi: zaman aşımı"));   // neden artık kalıcı günlükte
        Assert.Contains(gunluk.Satirlar, s => s.Contains("aykırı fiyat 230"));

        gercek.Hatali = false;
        gercek.Fiyat = 346.99m;
        Assert.Equal(346.99m, await fiyatlar.GuncelFiyatAlAsync(aapl));
    }

    [Fact]
    public async Task AcilistaBeslenenFiltre_IlkFiyatiDaDenetler()
    {
        // Olayın birebir hali: uygulama yeni açıldı, ilk Finnhub isteği hata verdi.
        var yedek = new SahteFiyatSaglayici();
        yedek.FiyatBelirle("AAPL", 230m);
        var filtre = new AykiriFiyatFiltresi();
        filtre.SonGecerliAyarla("AAPL", 347.03m);   // veritabanındaki son kayıt
        var fiyatlar = new BilesikFiyatSaglayici(yedek, filtre);
        fiyatlar.SaglayiciKaydet(Piyasa.ABD, new HataliFiyatSaglayici());

        Assert.Equal(347.03m, await fiyatlar.GuncelFiyatAlAsync(Ornek.Aapl()));
    }

    // ================= Fiyat geçmişi (kayıt) =================

    private static FiyatGecmisiServisi Servis(PortfolioSimContext baglam, IUygulamaGunlugu? gunluk = null,
        AykiriFiyatAyarlari? ayarlar = null) =>
        new(new FiyatGecmisiDeposu(baglam), aykiriAyarlar: ayarlar, gunluk: gunluk);

    private static Varlik AaplEkle(PortfolioSimContext baglam)
    {
        var aapl = Ornek.Aapl();
        baglam.Varliklar.Add(aapl);
        baglam.SaveChanges();
        return aapl;
    }

    [Fact]
    public void Gecmis_AykiriFiyatKaydedilmez_Loglanir_NormalFiyatKaydedilir()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var aapl = AaplEkle(baglam);
        var gunluk = new BellekGunlugu();
        var servis = Servis(baglam, gunluk);

        Assert.Single(servis.KaydetGerekirse([(aapl, 347.03m, "Finnhub")], T0));
        Assert.Empty(servis.KaydetGerekirse([(aapl, 230m, "Simülasyon")], T0.AddMinutes(1)));
        Assert.Single(servis.KaydetGerekirse([(aapl, 346.99m, "Finnhub")], T0.AddMinutes(2)));

        Assert.Equal([347.03m, 346.99m], baglam.FiyatGecmisi.OrderBy(f => f.Zaman).Select(f => f.Fiyat).ToList());
        Assert.Contains(gunluk.Satirlar, s => s.Contains("[Fiyat geçmişi] AAPL (Simülasyon)") && s.Contains("reddedildi"));
    }

    [Fact]
    public void Gecmis_YenidenAcilinca_IlkFiyatVeritabanindakiSonKayitlaKarsilastirilir()
    {
        using var vt = new BellekVeriTabani();
        Varlik aapl;
        using (var baglam = vt.YeniBaglam())
        {
            aapl = AaplEkle(baglam);
            Servis(baglam).KaydetGerekirse([(aapl, 347.03m, "Finnhub")], T0);
        }

        using var yeniBaglam = vt.YeniBaglam();   // uygulama kapanıp açıldı: bellekteki filtre boş
        var servis = Servis(yeniBaglam);
        Assert.Empty(servis.KaydetGerekirse([(aapl, 230m, "Simülasyon")], T0.AddMinutes(5)));
        Assert.Equal(1, yeniBaglam.FiyatGecmisi.Count());
    }

    [Fact]
    public void Gecmis_ArtArdaAykirilar_KilitlenmeYok_GercekSicramaSonundaKaydedilir()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var aapl = AaplEkle(baglam);
        var servis = Servis(baglam);

        servis.KaydetGerekirse([(aapl, 100m, "Test")], T0);
        Assert.Empty(servis.KaydetGerekirse([(aapl, 150m, "Test")], T0.AddMinutes(1)));
        Assert.Empty(servis.KaydetGerekirse([(aapl, 151m, "Test")], T0.AddMinutes(2)));
        Assert.Single(servis.KaydetGerekirse([(aapl, 150.5m, "Test")], T0.AddMinutes(3)));   // 3. tutarlı fiyat: kabul
        Assert.Single(servis.KaydetGerekirse([(aapl, 152m, "Test")], T0.AddMinutes(4)));
    }

    // ================= Tek seferlik bakım =================

    private static void KayitlariEkle(PortfolioSimContext baglam, Varlik varlik, params decimal[] fiyatlar)
    {
        for (int i = 0; i < fiyatlar.Length; i++)
            baglam.FiyatGecmisi.Add(new FiyatKaydi(varlik, fiyatlar[i], T0.AddMinutes(i), FiyatKaydiTuru.Dakikalik,
                fiyatlar[i] == 230m ? "Simülasyon" : "Finnhub + simüle gün içi hareket"));
        baglam.SaveChanges();
    }

    [Fact]
    public void Bakim_TekTickCukuruSiler_GercekSicramayaDokunmaz_IkinciCalistirmadaBirSeySilmez()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var aapl = Ornek.Aapl();
        var thyao = Ornek.Thyao();
        baglam.Varliklar.AddRange(aapl, thyao);
        baglam.SaveChanges();

        KayitlariEkle(baglam, aapl, 347.03m, 347.10m, 230m, 346.99m, 347.20m);   // olaydaki gibi tek çukur
        KayitlariEkle(baglam, thyao, 300m, 301m, 400m, 401m, 402m, 403m);         // gerçek ve kalıcı sıçrama
        var gunluk = new BellekGunlugu();
        var servis = Servis(baglam, gunluk);

        var silinen = servis.AykiriKayitlariTemizle();

        var tek = Assert.Single(silinen);
        Assert.Equal(230m, tek.Fiyat);
        Assert.Equal([347.03m, 347.10m, 346.99m, 347.20m],
            baglam.FiyatGecmisi.Where(f => f.VarlikId == aapl.Id).OrderBy(f => f.Zaman).Select(f => f.Fiyat).ToList());
        Assert.Equal(6, baglam.FiyatGecmisi.Count(f => f.VarlikId == thyao.Id));
        Assert.Contains(gunluk.Satirlar, s => s.Contains("Bakım: bozuk kayıt silindi") && s.Contains("AAPL"));

        Assert.Empty(servis.AykiriKayitlariTemizle());
    }

    [Fact]
    public void Bakim_YenidenSabitlenenKurSilinmez_KomsusunaYakinKayitBozukSayilmaz()
    {
        // Gerçek veritabanındaki durum: simülasyon bir oturumda 76'ya kaymış, yeniden açılışta TCMB kuruna (66,43)
        // sabitlenmiş, sonra yine yükselip eski seviyenin %10 yakınına (68,49) gelmiş. 66,43 ve 66,79 birbirine ve
        // sonraki 68,49'a yakın: tek tick'lik çukur değil, silinmemeli.
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var aapl = AaplEkle(baglam);
        KayitlariEkle(baglam, aapl, 74.83m, 75.99m, 66.432m, 66.793m, 68.4877m, 67.6989m);

        Assert.Empty(Servis(baglam).AykiriKayitlariTemizle());
        Assert.Equal(6, baglam.FiyatGecmisi.Count());
    }

    [Fact]
    public void Bakim_SondakiBelirsizAykiriSilinmez()
    {
        // Son kayıt aykırı ama sonrası yok: bozuk mu gerçek sıçramanın başı mı bilinemez, temkinli davranılır.
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var aapl = AaplEkle(baglam);
        KayitlariEkle(baglam, aapl, 347m, 348m, 230m);

        Assert.Empty(Servis(baglam).AykiriKayitlariTemizle());
        Assert.Equal(3, baglam.FiyatGecmisi.Count());
    }
}
