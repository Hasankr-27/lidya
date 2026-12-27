using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Lidya.Business.Motor;
using Lidya.Business.Portfoy;
using Lidya.Business.Servisler;
using Lidya.Data.Baglam;
using Lidya.Domain.Emirler;
using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;

namespace Lidya.Tests;

/// <summary>
/// Simülasyon (hesap) yönetimi: listeleme, geçiş, yeniden adlandırma, ilişkili kayıtlarla silme ve
/// son simülasyonun korunması. Her "yeniden açılış" yeni bir DbContext'tir.
/// </summary>
public class SimulasyonYonetimiTestleri
{
    private static EmirMotoru ThyaoMotoru(decimal fiyat = 100m)
    {
        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("THYAO", fiyat);
        return new EmirMotoru(fiyatlar, Ornek.Kur());
    }

    /// <summary>
    /// İki simülasyon: "Aktif" (10 THYAO alınmış → işlem + pozisyon, bir de bekleyen limit emir) ve "Boş" (sadece nakit).
    /// THYAO için bir fiyat geçmişi kaydı da yazılır.
    /// </summary>
    private static async Task<(int Aktif, int Bos)> IkiSimulasyonHazirla(BellekVeriTabani vt)
    {
        using var baglam = vt.YeniBaglam();
        var s = new TestServisleri(baglam, ThyaoMotoru());
        var thyao = s.Varliklar.Ekle(Ornek.Thyao());

        var aktif = s.Hesaplar.Olustur("Aktif");
        s.Hesaplar.ParaYatir(aktif.Id, 10_000m);
        s.Emirler.EmirVer(new PiyasaEmri(aktif, thyao, EmirYonu.Al, 10));
        await s.Emirler.BekleyenleriIsleAsync();                          // 10 × 100 TL gerçekleşir
        s.Emirler.EmirVer(new LimitEmri(aktif, thyao, EmirYonu.Al, 5, 50m)); // bekler (fiyat 100)

        var bos = s.Hesaplar.Olustur("Boş");
        s.Hesaplar.ParaYatir(bos.Id, 2_500m);

        baglam.FiyatGecmisi.Add(new FiyatKaydi(thyao, 100m, DateTime.UtcNow, FiyatKaydiTuru.Dakikalik, "Test"));
        baglam.SaveChanges();
        return (aktif.Id, bos.Id);
    }

    // ---- Listeleme ----

    [Fact]
    public async Task Ozetler_HerSimulasyonunNakitPortfoyDegeriVeIslemSayisiniVerir()
    {
        using var vt = new BellekVeriTabani();
        var (aktifId, bosId) = await IkiSimulasyonHazirla(vt);

        using var baglam = vt.YeniBaglam();
        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("THYAO", 120m);   // fiyat yükseldi: 10 × 120 = 1.200 TL pozisyon değeri
        var ozetler = await new TestServisleri(baglam).Hesaplar
            .OzetleriListeleAsync(new PortfoyHesaplayici(fiyatlar, Ornek.Kur()));

        Assert.Equal(2, ozetler.Count);
        var aktif = ozetler.Single(o => o.Id == aktifId);
        Assert.Equal("Aktif", aktif.Ad);
        Assert.Equal(ParaBirimi.TRY, aktif.ParaBirimi);
        Assert.Equal(10_000m - 1_000m, aktif.Nakit);   // 10 × 100 TL alış (test motorunda komisyon yok)
        Assert.Equal(aktif.Nakit + 1_200m, aktif.PortfoyDegeri);
        Assert.Equal(1, aktif.IslemSayisi);                // bekleyen limit emir işlem sayılmaz
        Assert.Equal(DateTimeKind.Utc, aktif.OlusturmaZamani.Kind);
        Assert.True(DateTime.UtcNow - aktif.OlusturmaZamani < TimeSpan.FromMinutes(1));

        var bos = ozetler.Single(o => o.Id == bosId);
        Assert.Equal(2_500m, bos.PortfoyDegeri);
        Assert.Equal(0, bos.IslemSayisi);
    }

    [Fact]
    public async Task Ozetler_FiyatAlinamazsaPortfoyDegeriBosKalirListeYineGelir()
    {
        using var vt = new BellekVeriTabani();
        var (aktifId, _) = await IkiSimulasyonHazirla(vt);

        using var baglam = vt.YeniBaglam();
        var hesaplayici = new PortfoyHesaplayici(new FiyatYokSaglayici(), Ornek.Kur());
        var ozetler = await new TestServisleri(baglam).Hesaplar.OzetleriListeleAsync(hesaplayici);

        Assert.Equal(2, ozetler.Count);
        Assert.Null(ozetler.Single(o => o.Id == aktifId).PortfoyDegeri);
    }

    // ---- Geçiş ve son kullanılan ----

    [Fact]
    public async Task Ac_SimulasyonaGecer_YenidenAcilincaSonKullanilanGelir()
    {
        using var vt = new BellekVeriTabani();
        var (aktifId, bosId) = await IkiSimulasyonHazirla(vt);
        var t0 = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

        using (var baglam = vt.YeniBaglam())
        {
            var s = new TestServisleri(baglam);
            s.Hesaplar.Ac(bosId, t0);
            var acilan = s.Hesaplar.Ac(aktifId, t0.AddMinutes(5));

            // Açılan simülasyonun verisi kendine ait: diğerinin emir ve işlemleri karışmaz.
            Assert.Equal(aktifId, acilan.Id);
            Assert.Single(acilan.Pozisyonlar);
            Assert.Equal(2, s.Emirler.HesabinEmirleri(aktifId).Count);
            Assert.Empty(s.Emirler.HesabinEmirleri(bosId));
            Assert.Empty(s.Islemler.HesabinIslemleri(bosId));
        }

        using (var baglam = vt.YeniBaglam())   // uygulama kapandı, açıldı
        {
            var s = new TestServisleri(baglam);
            Assert.Equal(aktifId, s.Hesaplar.SonKullanilaniGetir()!.Id);

            s.Hesaplar.Ac(bosId, t0.AddMinutes(10));   // geri geçiş
        }

        using (var baglam = vt.YeniBaglam())
            Assert.Equal(bosId, new TestServisleri(baglam).Hesaplar.SonKullanilaniGetir()!.Id);
    }

    [Fact]
    public void SonKullanilan_HicAcilmamissaEnSonOlusturulanGelir_HesapYoksaNull()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Hesaplar;

        Assert.Null(servis.SonKullanilaniGetir());
        servis.Olustur("Birinci");
        var ikinci = servis.Olustur("İkinci");
        Assert.Equal(ikinci.Id, servis.SonKullanilaniGetir()!.Id);
    }

    // ---- Yeniden adlandırma ----

    [Fact]
    public void AdDegistir_YeniAdKaydedilir_KendiAdininHarfDegisikligineIzinVerilir()
    {
        using var vt = new BellekVeriTabani();
        int id;
        using (var baglam = vt.YeniBaglam())
        {
            var servis = new TestServisleri(baglam).Hesaplar;
            id = servis.Olustur("simülasyon a").Id;
            servis.AdDegistir(id, "  Simülasyon A  ");   // kendi adı: çakışma sayılmaz, boşluklar kırpılır
        }

        using (var baglam = vt.YeniBaglam())
            Assert.Equal("Simülasyon A", new TestServisleri(baglam).Hesaplar.Getir(id).Ad);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AdDegistir_BosAdReddedilir(string ad)
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Hesaplar;
        var hesap = servis.Olustur("Birikim");

        var hata = Assert.Throws<IslemReddedildiException>(() => servis.AdDegistir(hesap.Id, ad));
        Assert.Equal("Simülasyon adı boş olamaz.", hata.Message);
        Assert.Equal("Birikim", servis.Getir(hesap.Id).Ad);
    }

    [Fact]
    public void AdDegistir_BaskaSimulasyonunAdiReddedilir_BuyukKucukHarfFarkEtmez()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Hesaplar;
        servis.Olustur("İstanbul");
        var diger = servis.Olustur("Ankara");

        // Türkçe kurallarıyla "istanbul" = "İstanbul" (i/İ eşleşmesi).
        var hata = Assert.Throws<IslemReddedildiException>(() => servis.AdDegistir(diger.Id, "istanbul"));
        Assert.Contains("zaten var", hata.Message);
        Assert.Equal("Ankara", servis.Getir(diger.Id).Ad);

        // Aynı kural yeni simülasyon açarken de geçerli.
        Assert.Throws<IslemReddedildiException>(() => servis.Olustur("ANKARA"));
        Assert.Equal(2, servis.Listele().Count);
    }

    [Fact]
    public void YeniAdOner_SilinenNumaralarlaCakismaz()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Hesaplar;
        servis.Olustur(servis.YeniAdOner());        // Simülasyon 1
        var ikinci = servis.Olustur(servis.YeniAdOner());   // Simülasyon 2
        servis.Olustur(servis.YeniAdOner());        // Simülasyon 3
        servis.Sil(ikinci.Id);

        // 2 hesap kaldı; "Simülasyon 3" dolu olduğu için 4 önerilir.
        Assert.Equal("Simülasyon 4", servis.YeniAdOner());
    }

    // ---- Ad kuralları (yeni simülasyon ve yeniden adlandırma aynı kurallardan geçer) ----

    [Fact]
    public void Olustur_AdKirpilarakKaydedilir()
    {
        using var vt = new BellekVeriTabani();
        int id;
        using (var baglam = vt.YeniBaglam())
            id = new TestServisleri(baglam).Hesaplar.Olustur("   Yaz Dönemi  ").Id;

        using (var baglam = vt.YeniBaglam())
            Assert.Equal("Yaz Dönemi", new TestServisleri(baglam).Hesaplar.Getir(id).Ad);
    }

    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    public void Olustur_BosAdReddedilir_HesapAcilmaz(string ad)
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Hesaplar;

        var hata = Assert.Throws<IslemReddedildiException>(() => servis.Olustur(ad));
        Assert.Equal("Simülasyon adı boş olamaz.", hata.Message);
        Assert.Empty(servis.Listele());
    }

    [Fact]
    public void Olustur_KirkKarakterKabul_KirkBirReddedilir_BosluklarSayilmaz()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Hesaplar;

        Assert.Equal(40, HesapServisi.AdEnUzun);
        string kirk = new('a', 40);
        Assert.Equal(kirk, servis.Olustur("  " + kirk + "  ").Ad);   // kırpıldıktan sonra 40: geçerli

        var hata = Assert.Throws<IslemReddedildiException>(() => servis.Olustur(new string('b', 41)));
        Assert.Contains("en fazla 40 karakter", hata.Message);
        Assert.Single(servis.Listele());
    }

    [Fact]
    public void Olustur_AyniAdIkinciKezAcilamaz_BosluklarVeHarfFarkiSayilmaz()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Hesaplar;
        servis.Olustur("Simülasyon 1");

        var hata = Assert.Throws<IslemReddedildiException>(() => servis.Olustur("  SİMÜLASYON 1 "));
        Assert.Equal("'SİMÜLASYON 1' adında bir simülasyon zaten var. Başka bir ad seçin.", hata.Message);
        Assert.Single(servis.Listele());
    }

    [Fact]
    public void AdDegistir_KirkBirKarakterReddedilir_EskiAdKalir()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Hesaplar;
        var hesap = servis.Olustur("Birikim");

        var hata = Assert.Throws<IslemReddedildiException>(() => servis.AdDegistir(hesap.Id, new string('x', 41)));
        Assert.Contains("en fazla 40 karakter", hata.Message);
        Assert.Equal("Birikim", servis.Getir(hesap.Id).Ad);
    }

    [Fact]
    public void AdHatasi_PencereninKullandigiKural_OlusturlaAyni()
    {
        var adlar = new[] { "Simülasyon 1", "Kış" };

        Assert.Null(HesapServisi.AdHatasi("  Simülasyon 2 ", adlar));
        Assert.Equal("Simülasyon adı boş olamaz.", HesapServisi.AdHatasi("   ", adlar));
        Assert.Equal("Simülasyon adı boş olamaz.", HesapServisi.AdHatasi(null, adlar));
        Assert.Contains("en fazla 40 karakter", HesapServisi.AdHatasi(new string('a', 41), adlar));
        Assert.Contains("zaten var", HesapServisi.AdHatasi("KIŞ", adlar));   // Türkçe büyük harf: "kış" = "KIŞ"
    }

    [Fact]
    public void AdlariListele_KayitliAdlariVerir()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Hesaplar;
        servis.Olustur("A");
        servis.Olustur("B");

        Assert.Equal(new[] { "A", "B" }, servis.AdlariListele().OrderBy(a => a));
    }

    // ---- Silme ----

    [Fact]
    public async Task Sil_EmirIslemVePozisyonlarlaBirlikteSilinir_DigerSimulasyonVeFiyatGecmisiKalir()
    {
        using var vt = new BellekVeriTabani();
        var (aktifId, bosId) = await IkiSimulasyonHazirla(vt);

        using (var baglam = vt.YeniBaglam())
            new TestServisleri(baglam).Hesaplar.Sil(aktifId);

        using (var baglam = vt.YeniBaglam())   // yeniden açıp tablolara doğrudan bak: yetim kayıt yok
        {
            Assert.False(baglam.Hesaplar.Any(h => h.Id == aktifId));
            Assert.False(baglam.Emirler.Any(e => e.HesapId == aktifId));
            Assert.False(baglam.Islemler.Any(i => i.HesapId == aktifId));
            Assert.False(baglam.Pozisyonlar.Any(p => p.HesapId == aktifId));

            // Diğer simülasyon, varlık ve fiyat geçmişi (varlığa ait) yerinde.
            Assert.Equal(2_500m, baglam.Hesaplar.Single(h => h.Id == bosId).Bakiye);
            Assert.True(baglam.Varliklar.Any(v => v.Sembol == "THYAO"));
            Assert.Equal(1, baglam.FiyatGecmisi.Count());
        }
    }

    [Fact]
    public async Task Sil_SonKalanSimulasyonSilinemez()
    {
        using var vt = new BellekVeriTabani();
        var (aktifId, bosId) = await IkiSimulasyonHazirla(vt);

        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Hesaplar;
        Assert.Null(servis.SilmeEngeli(bosId));   // iki simülasyon varken silinebilir
        servis.Sil(bosId);

        Assert.Contains("son kalan simülasyon", servis.SilmeEngeli(aktifId));   // arayüz sormadan önce buna bakar
        var hata = Assert.Throws<IslemReddedildiException>(() => servis.Sil(aktifId));
        Assert.Contains("son kalan simülasyon", hata.Message);

        using var yeniBaglam = vt.YeniBaglam();
        Assert.Single(yeniBaglam.Hesaplar);
        Assert.Equal(2, yeniBaglam.Emirler.Count());   // hiçbir şey silinmedi
    }

    [Fact]
    public void Sil_OlmayanSimulasyonKayitBulunamadiVerir()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var servis = new TestServisleri(baglam).Hesaplar;
        servis.Olustur("Tek");

        Assert.Throws<KayitBulunamadiException>(() => servis.Sil(999));
    }

    // ---- Migration ----

    [Fact]
    public void Migration_EskiHesaplaraOlusturmaZamaniAtar()
    {
        // Eski şemada (önceki migration) bir hesap ve emri varken yeni migration çalışınca oluşturma zamanı
        // ilk emrin zamanı olur; emri olmayan hesaba migration anı yazılır (0001-01-01 kalmaz).
        using var vt = new BellekVeriTabani(semaOlustur: false);
        using var baglam = vt.YeniBaglam();
        var gocmen = baglam.GetService<IMigrator>();
        gocmen.Migrate("20261201154016_FiyatKaynagiVeTuru");

        baglam.Database.ExecuteSqlRaw("""
            INSERT INTO Varliklar (Id, Sembol, Ad, Tur, Piyasa, ParaBirimi) VALUES (1, 'THYAO', 'THY', 'Hisse', 'BIST', 'TRY');
            INSERT INTO Hesaplar (Id, Ad, ParaBirimi, Bakiye) VALUES (1, 'Eski', 'TRY', 0), (2, 'Emirsiz', 'TRY', 0);
            INSERT INTO Emirler (Id, HesapId, VarlikId, Yon, Adet, Durum, EmirTuru, OlusturmaZamani)
                VALUES (1, 1, 1, 'Al', '1', 'Bekliyor', 'Piyasa', '2026-11-02 09:30:00');
            """);

        gocmen.Migrate();
        baglam.ChangeTracker.Clear();

        Assert.Equal(new DateTime(2026, 11, 2, 9, 30, 0, DateTimeKind.Utc), baglam.Hesaplar.Single(h => h.Id == 1).OlusturmaZamani);
        Assert.True(DateTime.UtcNow - baglam.Hesaplar.Single(h => h.Id == 2).OlusturmaZamani < TimeSpan.FromMinutes(1));
        Assert.All(baglam.Hesaplar.ToList(), h => Assert.Null(h.SonKullanimZamani));
    }

    /// <summary>Her fiyat isteğinde "fiyat alınamadı" veren sağlayıcı.</summary>
    private sealed class FiyatYokSaglayici : Lidya.Business.Fiyat.IFiyatSaglayici
    {
        public string KaynakAdi => "Yok";

        public Task<decimal> GuncelFiyatAlAsync(Varlik varlik) =>
            throw new FiyatAlinamadiException(varlik.Sembol, "test");
    }
}
