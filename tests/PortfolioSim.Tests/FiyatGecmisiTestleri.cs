using Microsoft.EntityFrameworkCore;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Motor;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>
/// Fiyat geçmişi: dakikada bir kayıt kuralı, açılışta son 24 saat, 7 günden eskilerin temizlenmesi.
/// Zaman servise parametre olarak verildiği için "1 dakika sonra", "8 gün önce" gibi durumlar beklemeden denenir.
/// </summary>
public class FiyatGecmisiTestleri
{
    private static readonly DateTime T0 = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static FiyatGecmisiServisi Servis(PortfolioSimContext baglam) => new(new FiyatGecmisiDeposu(baglam));

    /// <summary>Varlıkları veritabanına ekler (fiyat kaydı bir varlığa bağlıdır).</summary>
    private static (Varlik Aapl, Varlik Thyao) VarliklariEkle(PortfolioSimContext baglam)
    {
        var aapl = Ornek.Aapl();
        var thyao = Ornek.Thyao();
        baglam.Varliklar.AddRange(aapl, thyao);
        baglam.SaveChanges();
        return (aapl, thyao);
    }

    // ---- Kayıt sıklığı ----

    [Fact]
    public void AyniVarlik_60SaniyeDolmadan_IkinciKezKaydedilmez()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var (aapl, _) = VarliklariEkle(baglam);
        var servis = Servis(baglam);

        Assert.Single(servis.KaydetGerekirse([(aapl, 200m, "Test")], T0));
        Assert.Empty(servis.KaydetGerekirse([(aapl, 201m, "Test")], T0.AddSeconds(3)));    // fiyat akışı turu
        Assert.Empty(servis.KaydetGerekirse([(aapl, 202m, "Test")], T0.AddSeconds(59)));
        Assert.Single(servis.KaydetGerekirse([(aapl, 203m, "Test")], T0.AddSeconds(60)));  // tam 1 dakika: kaydedilir

        Assert.Equal([200m, 203m], baglam.FiyatGecmisi.OrderBy(f => f.Zaman).Select(f => f.Fiyat).ToList());
    }

    [Fact]
    public void FarkliVarliklar_BirbirindenBagimsizKaydedilir()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var (aapl, thyao) = VarliklariEkle(baglam);
        var servis = Servis(baglam);

        servis.KaydetGerekirse([(aapl, 200m, "Test")], T0);
        var yazilan = servis.KaydetGerekirse([(aapl, 201m, "Test"), (thyao, 300m, "Test")], T0.AddSeconds(10));

        // AAPL için süre dolmadı; THYAO'nun hiç kaydı yoktu, yazılır.
        var kayit = Assert.Single(yazilan);
        Assert.Equal(thyao.Id, kayit.VarlikId);
    }

    [Fact]
    public void FiyatAlinamadiysa_SifirFiyatKaydedilmez()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var (aapl, _) = VarliklariEkle(baglam);

        Assert.Empty(Servis(baglam).KaydetGerekirse([(aapl, 0m, "Test")], T0));
        Assert.Equal(0, baglam.FiyatGecmisi.Count());
    }

    [Fact]
    public void UygulamaYenidenAcilinca_SonKayitZamaniVeritabanindanOkunur()
    {
        using var vt = new BellekVeriTabani();
        Varlik aapl;
        using (var baglam = vt.YeniBaglam())
        {
            (aapl, _) = VarliklariEkle(baglam);
            Servis(baglam).KaydetGerekirse([(aapl, 200m, "Test")], T0);
        }

        // Yeni bağlam + yeni servis = uygulama kapatılıp açıldı. 20 sn sonra tekrar kayıt yazılmamalı.
        using (var baglam = vt.YeniBaglam())
        {
            var varlik = baglam.Varliklar.Single(v => v.Sembol == "AAPL");
            var servis = Servis(baglam);
            Assert.Empty(servis.KaydetGerekirse([(varlik, 201m, "Test")], T0.AddSeconds(20)));
            Assert.Single(servis.KaydetGerekirse([(varlik, 202m, "Test")], T0.AddSeconds(61)));
        }
    }

    [Fact]
    public void YazmaHatasinda_AnlamliHataVerir_KayitTakipteKalmaz_SonrakiTurdaTekrarDenenir()
    {
        using var vt = new BellekVeriTabani();
        Varlik aapl;
        using (var baglam = vt.YeniBaglam())
            (aapl, _) = VarliklariEkle(baglam);

        using (var hataliBaglam = vt.YakalayiciliBaglam(new HataVerenKayitYakalayici()))
        {
            var varlik = hataliBaglam.Varliklar.Single(v => v.Sembol == "AAPL");
            var servis = Servis(hataliBaglam);

            Assert.Throws<VeriKaydedilemediException>(() => servis.KaydetGerekirse([(varlik, 200m, "Test")], T0));

            // Yazılamayan kayıt EF'nin takibinde "eklenecek" olarak kalmamalı, yoksa sonraki emir kaydına karışır.
            Assert.DoesNotContain(hataliBaglam.ChangeTracker.Entries<FiyatKaydi>(), e => e.State == EntityState.Added);
        }

        // Başarısız deneme "son kayıt" sayılmaz: aynı anda tekrar denenince yazılır.
        using (var baglam = vt.YeniBaglam())
        {
            var varlik = baglam.Varliklar.Single(v => v.Sembol == "AAPL");
            Assert.Single(Servis(baglam).KaydetGerekirse([(varlik, 200m, "Test")], T0));
        }
    }

    // ---- Gösterim: son 24 saat ----

    [Fact]
    public void GosterimKayitlari_Son24Saati_EskidenYeniyeVeVarlikBilgisiyleDoner()
    {
        using var vt = new BellekVeriTabani();
        using (var baglam = vt.YeniBaglam())
        {
            var (aapl, thyao) = VarliklariEkle(baglam);
            baglam.FiyatGecmisi.AddRange(
                new FiyatKaydi(aapl, 190m, T0.AddHours(-25), FiyatKaydiTuru.Dakikalik, "Test"),    // 24 saatten eski: gelmez
                new FiyatKaydi(thyao, 300m, T0.AddHours(-1), FiyatKaydiTuru.Dakikalik, "Test"),
                new FiyatKaydi(aapl, 195m, T0.AddHours(-23), FiyatKaydiTuru.Dakikalik, "Test"));
            baglam.SaveChanges();
        }

        using (var baglam = vt.YeniBaglam())
        {
            var kayitlar = Servis(baglam).GosterimKayitlari(T0);

            Assert.Equal([195m, 300m], kayitlar.Select(k => k.Fiyat).ToList());   // eskiden yeniye
            Assert.Equal(["AAPL", "THYAO"], kayitlar.Select(k => k.Varlik.Sembol).ToList());
            Assert.All(kayitlar, k => Assert.Equal(DateTimeKind.Utc, k.Zaman.Kind));   // ToLocalTime doğru çalışsın
        }
    }

    // ---- Saklama: 7 gün ----

    [Fact]
    public void EskileriTemizle_7GundenEskiKayitlariSiler_DigerlerineDokunmaz()
    {
        using var vt = new BellekVeriTabani();
        using (var baglam = vt.YeniBaglam())
        {
            var (aapl, _) = VarliklariEkle(baglam);
            baglam.FiyatGecmisi.AddRange(
                new FiyatKaydi(aapl, 180m, T0.AddDays(-8), FiyatKaydiTuru.Dakikalik, "Test"),
                new FiyatKaydi(aapl, 181m, T0.AddDays(-7).AddMinutes(-1), FiyatKaydiTuru.Dakikalik, "Test"),
                new FiyatKaydi(aapl, 190m, T0.AddDays(-6), FiyatKaydiTuru.Dakikalik, "Test"),
                new FiyatKaydi(aapl, 200m, T0, FiyatKaydiTuru.Dakikalik, "Test"));
            baglam.SaveChanges();
        }

        using (var baglam = vt.YeniBaglam())
        {
            Assert.Equal(2, Servis(baglam).EskileriTemizle(T0));
            Assert.Equal([190m, 200m], baglam.FiyatGecmisi.OrderBy(f => f.Zaman).Select(f => f.Fiyat).ToList());
        }
    }

    // ---- Migration ve oturum ----

    [Fact]
    public void Migration_FiyatGecmisiTablosunuKurar_OturumServisiKullanabilir()
    {
        using var vt = new BellekVeriTabani(semaOlustur: false);   // tablo migration ile kurulacak
        var motor = new EmirMotoru(new SimuleFiyatSaglayici(seed: 1), Ornek.Kur());

        using (var oturum = new PortfoySimOturumu(vt.Ayarlar, motor))
        {
            var aapl = oturum.Varliklar.SembolIleGetir("AAPL");   // katalogdan gelir
            Assert.Single(oturum.FiyatGecmisi.KaydetGerekirse([(aapl, 200m, "Test")], T0));
        }

        using (var oturum = new PortfoySimOturumu(vt.Ayarlar, motor))
        {
            var kayit = Assert.Single(oturum.FiyatGecmisi.GosterimKayitlari(T0.AddMinutes(5)));
            Assert.Equal("AAPL", kayit.Varlik.Sembol);
            Assert.Equal(T0, kayit.Zaman);
        }
    }

    // ---- Domain ----

    [Fact]
    public void FiyatKaydi_UtcOlmayanZamaniGecersizFiyatiVeKaynaksizKaydiReddeder()
    {
        Assert.Throws<ArgumentException>(() => new FiyatKaydi(Ornek.Aapl(), 200m, DateTime.Now, FiyatKaydiTuru.Dakikalik, "Test"));
        Assert.Throws<ArgumentException>(() => new FiyatKaydi(Ornek.Aapl(), 0m, T0, FiyatKaydiTuru.Dakikalik, "Test"));
        Assert.Throws<ArgumentException>(() => new FiyatKaydi(Ornek.Aapl(), 200m, T0, FiyatKaydiTuru.Gunluk, " "));
    }
}
