using Microsoft.EntityFrameworkCore;
using PortfolioSim.Business.Motor;
using PortfolioSim.Business.YapayZeka;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>
/// Doğal dille emir, 2. adım: onay akışı. Asistan taslak + Türkçe özet döndürür, emri ASLA kaydetmez.
/// Gerçek (bellekte) SQLite veritabanıyla çalışır; "model" SahteYapayZekaServisi'dir, gerçek API'ye gidilmez.
/// </summary>
public sealed class DogalDilEmirOnayTestleri : IDisposable
{
    private const decimal Komisyon = 0.001m;

    private readonly BellekVeriTabani _vt = new();
    private readonly PortfolioSimContext _baglam;
    private readonly EmirMotoru _motor;
    private readonly TestServisleri _s;
    private readonly Hesap _hesap;

    public DogalDilEmirOnayTestleri()
    {
        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("AAPL", 235.65m);
        fiyatlar.FiyatBelirle("THYAO", 300m);
        fiyatlar.FiyatBelirle("JPYTRY", 0.2234m);   // MSFT'nin fiyatı bilerek yok

        _baglam = _vt.YeniBaglam();
        _motor = new EmirMotoru(fiyatlar, Ornek.Kur(40m), Komisyon);
        _s = new TestServisleri(_baglam, _motor);
        foreach (var v in VarlikKatalogu.Olustur())
            _s.Varliklar.Ekle(v);
        _hesap = _s.Hesaplar.Olustur("Simülasyon 1");
        _s.Hesaplar.ParaYatir(_hesap.Id, 100_000m);
    }

    public void Dispose()
    {
        _baglam.Dispose();
        _vt.Dispose();
    }

    private AsistanServisi Asistan(SahteYapayZekaServisi? model = null, bool simulasyonAcik = true)
    {
        var emirTaslaklari = new DogalDilEmirServisi(model ?? new SahteYapayZekaServisi(Komisyon), _ =>
            Task.FromResult(simulasyonAcik ? EmirOrtami.Olustur(_s.Hesaplar, _s.Varliklar, _s.Emirler, _hesap.Id) : null));
        return new AsistanServisi(new SahteYapayZekaServisi(Komisyon), SistemTalimati.Olustur(Komisyon),
            emirTaslaklari: emirTaslaklari);
    }

    /// <summary>Veritabanında hiç emir yok: aynı bağlamda, kayıt sonrası ve yeni bir bağlamdan okununca.</summary>
    private void HicEmirYazilmadi()
    {
        Assert.Empty(_s.Emirler.HesabinEmirleri(_hesap.Id));
        Assert.Empty(_motor.BekleyenEmirler);
        _s.Hesaplar.ParaYatir(_hesap.Id, 1m);   // araya bir SaveChanges girse bile taslak emir yazılmamalı
        using var yeni = _vt.YeniBaglam();
        Assert.Equal(0, yeni.Emirler.Count());
        Assert.Empty(yeni.Islemler);
    }

    // ================= Onay bekleyen taslak =================

    [Fact]
    public async Task LimitAlis_OzetVeTahmin_EmirKaydedilmez()
    {
        var cevap = await Asistan().SorAsync("AAPL'yi 340 dolardan 5 adet al");

        var sonuc = Assert.IsType<EmirTaslagiSonucu>(cevap.EmirTaslagi);
        Assert.True(sonuc.OnayBekliyor);
        Assert.Equal(nameof(LimitEmri), sonuc.EmirSinifi);
        Assert.Equal(new EmirTaslagi("AAPL", EmirYonu.Al, EmirTuru.Limit, 5m, 340m), sonuc.Taslak);
        // 5 × 340 USD × 40 = 68.000 TRY + binde 1 komisyon 68 TRY
        Assert.Equal(68_068m, sonuc.Tahmin!.NetTutar);
        Assert.Equal(
            "AAPL için limit alış emri: 5 adet, 340,00 USD. Tahmini maliyet 68.068,00 TRY (komisyon dahil). " +
            "Not: güncel fiyat (235,65 USD) bu koşulu zaten sağlıyor; emri verirsen hemen gerçekleşebilir. " +
            "Onaylıyor musun? Onaylarsan emir formu doldurulur; emri \"Emir ver\" düğmesiyle sen verirsin.",
            cevap.Metin);

        HicEmirYazilmadi();
        Assert.Equal(100_001m, _s.Hesaplar.Getir(_hesap.Id).Bakiye);   // bakiye yalnızca test yatırmasıyla değişti
    }

    [Fact]
    public async Task NakitYetmiyorsa_OzetteUyarilir_TaslakYineGosterilir()
    {
        var cevap = await Asistan().SorAsync("AAPL'yi 340 dolardan 50 adet al");   // ≈ 680.680 TRY > 100.000 TRY

        Assert.True(cevap.EmirTaslagi!.OnayBekliyor);
        Assert.Contains("Uyarı: nakit bakiyen (100.000,00 TRY) bu tutara yetmiyor", cevap.Metin);
        HicEmirYazilmadi();
    }

    [Fact]
    public async Task NakitYeterliyse_UyariYok() =>
        Assert.DoesNotContain("Uyarı:", (await Asistan().SorAsync("THYAO'dan 10 adet al")).Metin);

    [Fact]
    public async Task PiyasaAlis_GuncelFiyattan_PiyasaEmri()
    {
        var cevap = await Asistan().SorAsync("THYAO'dan 10 adet al");

        Assert.Equal(nameof(PiyasaEmri), cevap.EmirTaslagi!.EmirSinifi);
        Assert.StartsWith("THYAO için piyasa alış emri: 10 adet, güncel fiyattan (şu an 300,00 TRY). " +
                          "Tahmini maliyet 3.003,00 TRY (komisyon dahil). Onaylıyor musun?", cevap.Metin);
        HicEmirYazilmadi();
    }

    [Fact]
    public async Task StopSatis_TahminiGelir_StopEmri()
    {
        var cevap = await Asistan().SorAsync("THYAO 280'in altına düşerse 10 adet sat");

        Assert.Equal(nameof(StopEmri), cevap.EmirTaslagi!.EmirSinifi);
        Assert.StartsWith("THYAO için stop satış emri: 10 adet, stop fiyatı 280,00 TRY. " +
                          "Tahmini gelir 2.797,20 TRY (komisyon düşülmüş). Onaylıyor musun?", cevap.Metin);
        HicEmirYazilmadi();
    }

    [Fact]
    public async Task FiyatYoksa_TaslakYineGosterilir_TutarHesaplanamadi()
    {
        var cevap = await Asistan().SorAsync("5 adet MSFT al");

        Assert.True(cevap.EmirTaslagi!.OnayBekliyor);
        Assert.Contains("Tahmini tutar şu an hesaplanamadı", cevap.Metin);
        HicEmirYazilmadi();
    }

    // ================= Emir oluşturulmayan durumlar =================

    [Fact]
    public async Task SifiraYuvarlananTutar_MotorKuraliylaReddedilir()
    {
        var cevap = await Asistan().SorAsync("0,01 adet JPYTRY al");

        Assert.False(cevap.EmirTaslagi!.OnayBekliyor);
        Assert.Contains("Tutar çok küçük", cevap.Metin);
        HicEmirYazilmadi();
    }

    [Fact]
    public async Task EksikAlan_TaslakYok_SoruSorulur()
    {
        var model = new SahteYapayZekaServisi(Komisyon, _ => """{"sembol":"AAPL","yon":"Al","emirTuru":null,"adet":null,"fiyat":null}""");

        var cevap = await Asistan(model).SorAsync("AAPL al bakalım");

        Assert.False(cevap.EmirTaslagi!.OnayBekliyor);
        Assert.Null(cevap.EmirTaslagi.Taslak);
        Assert.Null(cevap.EmirTaslagi.EmirSinifi);
        Assert.Contains("Kaç adet AAPL", cevap.Metin);
        HicEmirYazilmadi();
    }

    [Fact]
    public async Task SimulasyonAcikDegil_SoruSorulur()
    {
        var cevap = await Asistan(simulasyonAcik: false).SorAsync(EmirTaslagiAyiklayici.OrnekCumle);

        Assert.False(cevap.EmirTaslagi!.OnayBekliyor);
        Assert.Contains("simülasyon açık olmalı", cevap.Metin);
    }

    [Fact]
    public async Task OrtamHatasi_UygulamaCokmez_FormaYonlendirir()
    {
        var servis = new DogalDilEmirServisi(new SahteYapayZekaServisi(), _ => throw new InvalidOperationException("veritabanı meşgul"));

        var sonuc = await servis.TaslakOlusturAsync(EmirTaslagiAyiklayici.OrnekCumle);

        Assert.False(sonuc.OnayBekliyor);
        Assert.Contains("hazırlanamadı (veritabanı meşgul)", sonuc.Metin);
    }

    [Fact]
    public async Task EmirCumlesi_GecmiseEklenir_TaslakMesajdaKalir()
    {
        var asistan = Asistan();

        await asistan.SorAsync(EmirTaslagiAyiklayici.OrnekCumle);

        Assert.Equal(SoruNiyeti.Emir, asistan.SonNiyet);
        Assert.Equal(2, asistan.Gecmis.Count);
        Assert.Equal(SohbetRolu.Asistan, asistan.Gecmis[1].Rol);
        Assert.NotNull(asistan.Gecmis[1].EmirTaslagi?.Taslak);
    }

    [Fact]
    public async Task SoruCumlesi_TaslakUretmez()
    {
        var cevap = await Asistan().SorAsync("AAPL alayım mı?");

        Assert.Null(cevap.EmirTaslagi);
        HicEmirYazilmadi();
    }

    [Fact]
    public async Task TahminEt_EmriVeHesabiDegistirmez()
    {
        var hesap = _s.Hesaplar.Getir(_hesap.Id);
        var emir = new LimitEmri(hesap, _s.Varliklar.SembolIleGetir("AAPL"), EmirYonu.Al, 5m, 340m);

        var tahmin = await _s.Emirler.TahminEtAsync(emir);

        Assert.Equal(68_000m, tahmin.Tutar);
        Assert.Equal(68m, tahmin.Komisyon);
        Assert.Equal(340m, tahmin.BirimFiyat);
        Assert.Equal(235.65m, tahmin.GuncelFiyat);
        Assert.Equal(EmirDurumu.Bekliyor, emir.Durum);
        Assert.Equal(100_000m, hesap.Bakiye);
        HicEmirYazilmadi();
    }
}
