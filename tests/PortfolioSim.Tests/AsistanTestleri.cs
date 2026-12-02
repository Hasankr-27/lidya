using PortfolioSim.Business.YapayZeka;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Tests;

/// <summary>Asistan akışı: çevrimdışı şablon servis, bağlam sınırı, doğrulama ve sistem talimatı. İnternete çıkılmaz.</summary>
public class AsistanTestleri
{
    /// <summary>Kendisine ne gönderildiğini kaydeden sahte servis.</summary>
    private sealed class KaydedenServis : IYapayZekaServisi
    {
        public string AktifKaynak => "Kaydeden";
        public List<List<SohbetMesaji>> GonderilenGecmisler { get; } = new();
        public string? SonTalimat { get; private set; }

        public Task<string> CevapUretAsync(string sistemTalimati, List<SohbetMesaji> gecmis, string kullaniciMesaji, CancellationToken iptal)
        {
            SonTalimat = sistemTalimati;
            GonderilenGecmisler.Add(gecmis);
            return Task.FromResult("cevap: " + kullaniciMesaji);
        }
    }

    [Theory]
    [InlineData("Limit emri nedir?", "limit fiyatına")]
    [InlineData("Stop emri ne işe yarar?", "zararı sınırlamak")]
    [InlineData("Komisyon nasıl hesaplanıyor?", "binde 1")]
    [InlineData("Piyasa emri nedir?", "o anki fiyattan")]
    public async Task SahteServis_HazirSorulara_SablonCevapVerir(string soru, string beklenen)
    {
        var servis = new SahteYapayZekaServisi(komisyonOrani: 0.001m);

        string cevap = await servis.CevapUretAsync("talimat", new(), soru, CancellationToken.None);

        Assert.Contains(beklenen, cevap);
        Assert.Equal("Çevrimdışı yedek", servis.AktifKaynak);
    }

    [Theory]
    [InlineData("THYAO almalı mıyım?")]
    [InlineData("Limit emriyle AAPL alsam mı?")]
    [InlineData("Dolar yarın yükselir mi?")]
    [InlineData("Bana bir hisse öner")]
    public async Task SahteServis_TavsiyeVeTahminIsteginiReddeder(string soru)
    {
        string cevap = await new SahteYapayZekaServisi().CevapUretAsync("talimat", new(), soru, CancellationToken.None);

        Assert.StartsWith("Alım-satım tavsiyesi veremem", cevap);
    }

    [Fact]
    public async Task SahteServis_BilinmeyenSoruda_CevrimdisiOldugunuSoyler()
    {
        string cevap = await new SahteYapayZekaServisi().CevapUretAsync("talimat", new(), "Enflasyon nedir?", CancellationToken.None);

        Assert.Contains("çevrimdışı", cevap);
    }

    [Fact]
    public async Task Sohbet_SoruVeCevapGecmiseEklenir_KaynakYazilir()
    {
        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), SistemTalimati.Olustur(0.001m));

        var cevap = await asistan.SorAsync("  Limit emri nedir?  ");

        Assert.Equal(2, asistan.Gecmis.Count);
        Assert.Equal(SohbetRolu.Kullanici, asistan.Gecmis[0].Rol);
        Assert.Equal("Limit emri nedir?", asistan.Gecmis[0].Metin);   // baştaki/sondaki boşluk atılır
        Assert.Equal(SohbetRolu.Asistan, asistan.Gecmis[1].Rol);
        Assert.Same(cevap, asistan.Gecmis[1]);
        Assert.Equal("Çevrimdışı yedek", cevap.Kaynak);
    }

    [Fact]
    public async Task Sohbet_ModeleYalnizcaSon10MesajGider()
    {
        var servis = new KaydedenServis();
        var asistan = new AsistanServisi(servis, "talimat");

        for (int i = 1; i <= 7; i++)
            await asistan.SorAsync($"soru {i}");

        Assert.Equal(14, asistan.Gecmis.Count);   // tüm sohbet bellekte durur
        var sonGiden = servis.GonderilenGecmisler[^1];   // 7. soru gönderilirken 12 mesaj vardı
        Assert.Equal(10, sonGiden.Count);
        Assert.Equal("soru 2", sonGiden[0].Metin);       // en eski iki mesaj (soru 1 + cevabı) gitmez
        Assert.Equal("cevap: soru 6", sonGiden[^1].Metin);
        Assert.Empty(servis.GonderilenGecmisler[0]);     // ilk soruda geçmiş boş
        Assert.Equal("talimat", servis.SonTalimat);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Sohbet_BosSoru_AnlamliHataVerir_ServiseGitmez(string soru)
    {
        var servis = new KaydedenServis();
        var asistan = new AsistanServisi(servis, "talimat");

        var hata = await Assert.ThrowsAsync<GecersizSoruException>(() => asistan.SorAsync(soru));

        Assert.Equal("Lütfen bir soru yazın.", hata.Message);
        Assert.Empty(servis.GonderilenGecmisler);
        Assert.Empty(asistan.Gecmis);
    }

    [Fact]
    public async Task Sohbet_CokUzunSoru_Reddedilir()
    {
        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), "talimat");

        await Assert.ThrowsAsync<GecersizSoruException>(() => asistan.SorAsync(new string('a', AsistanServisi.EnUzunSoru + 1)));
    }

    [Fact]
    public async Task Sohbet_Temizle_GecmisiSiler()
    {
        var asistan = new AsistanServisi(new SahteYapayZekaServisi(), "talimat");
        await asistan.SorAsync("Stop emri ne işe yarar?");

        asistan.Temizle();

        Assert.Empty(asistan.Gecmis);
    }

    [Fact]
    public void SistemTalimati_DosyadanOkunur_TavsiyeYasagiVeKomisyonIcerir()
    {
        string talimat = SistemTalimati.Olustur(0.001m);

        Assert.StartsWith("Sen PortfolioSim adlı eğitim amaçlı", talimat);
        Assert.Contains("ASLA alım satım tavsiyesi verme", talimat);
        Assert.Contains("fiyat tahmini yapma", talimat);
        Assert.Contains("%0,1'i (binde 1)", talimat);
        Assert.DoesNotContain("{KOMISYON}", talimat);
    }

    [Fact]
    public void SistemTalimati_TavsiyeSorusundaTekCumleVeVerilerKurali()
    {
        string talimat = SistemTalimati.Olustur(0.001m);

        Assert.Contains("tek kısa cümlede tavsiye vermediğini ve kararın kullanıcıya ait olduğunu söyle", talimat);
        Assert.Contains("SANA VERİLEN VERİLERİ düzenli biçimde aktar", talimat);
        Assert.Contains("Uzun bir ret paragrafı yazma", talimat);
        Assert.Contains("kaynağı ve tarihi mutlaka yaz", talimat);
        Assert.Contains("bu veriye ulaşamadım", talimat);
    }

    [Fact]
    public async Task SahteServis_TavsiyeSorusu_VeriVarsaTekCumleArdindanVeriyiGosterir()
    {
        string talimat = "KURALLAR" + Environment.NewLine + PortfoyOzetiUreticisi.Baslik + Environment.NewLine + "Nakit: 100,00 TRY";

        string cevap = await new SahteYapayZekaServisi().CevapUretAsync(talimat, [], "THYAO almalı mıyım?", CancellationToken.None);

        Assert.StartsWith(SahteYapayZekaServisi.TavsiyeCumlesi, cevap);
        Assert.Contains("Nakit: 100,00 TRY", cevap);
        Assert.DoesNotContain("KURALLAR", cevap);   // kurallar kullanıcıya gösterilmez
    }

    [Fact]
    public void SistemTalimati_KomisyonsuzHesapta_KomisyonAlinmazDer()
    {
        Assert.Contains("komisyon alınmaz", SistemTalimati.Olustur(0m));
    }
}
