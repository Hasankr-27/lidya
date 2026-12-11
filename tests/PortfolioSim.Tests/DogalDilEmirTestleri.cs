using System.Text.Json;
using PortfolioSim.Business.YapayZeka;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>
/// Doğal dille emir, 1. adım: niyet ayrımı, yapılandırılmış JSON ayıklama ve C# doğrulaması.
/// "Model" yanıtı SahteYapayZekaServisi'nden gelir (kural tabanlı ya da testte verilen JSON); gerçek API'ye gidilmez.
/// </summary>
public class DogalDilEmirTestleri
{
    private static readonly List<Varlik> Katalog = VarlikKatalogu.Olustur();
    private static readonly Hesap Hesap = new("Test");

    /// <summary>Cümleyi sahte servisten JSON'a çevirir (isteğe bağlı sabit "model yanıtı" ile) ve doğrular.</summary>
    private static async Task<EmirTaslagiKarari> AyiklaAsync(string cumle, string? modelJsonu = null)
    {
        IYapilandirilmisYanitServisi model = new SahteYapayZekaServisi(emirJsonu: modelJsonu is null ? null : _ => modelJsonu);
        string json = await model.JsonUretAsync(EmirTaslagiAyiklayici.Talimat(Katalog), cumle, EmirTaslagiAyiklayici.Sema, CancellationToken.None);
        return EmirTaslagiAyiklayici.Dogrula(EmirTaslagiAyiklayici.JsonuCoz(json), Katalog, Hesap);
    }

    private static string Json(string? sembol, string? yon, string? tur, decimal? adet, decimal? fiyat) =>
        JsonSerializer.Serialize(new { sembol, yon, emirTuru = tur, adet, fiyat });

    // ================= Niyet =================

    [Theory]
    [InlineData("AAPL'yi 340 dolardan 5 adet al")]
    [InlineData("THYAO'dan 10 adet al")]
    [InlineData("THYAO 280'in altına düşerse 10 adet sat")]
    [InlineData("5 adet MSFT satın al")]
    [InlineData("NVDA için alış emri ver")]
    [InlineData("100 adet GARAN almak istiyorum")]
    public void EmirCumlesi_EmirNiyeti(string cumle) =>
        Assert.Equal(SoruNiyeti.Emir, NiyetSiniflandirici.Siniflandir(cumle));

    [Theory]
    [InlineData("AAPL alayım mı?")]
    [InlineData("10 adet AAPL alsam mı?")]
    [InlineData("Limit emri nasıl verilir")]
    [InlineData("Limit emri nedir?")]
    [InlineData("En çok nerede zarardayım?")]
    [InlineData("THYAO almalı mıyım")]
    public void SoruCumlesi_EmirNiyetiDegil(string cumle) =>
        Assert.NotEqual(SoruNiyeti.Emir, NiyetSiniflandirici.Siniflandir(cumle));

    // ================= Üç emir türü → doğru alt sınıf =================

    [Fact]
    public async Task FiyatliCumle_LimitEmri()
    {
        var karar = await AyiklaAsync("AAPL'yi 340 dolardan 5 adet al");

        var emir = Assert.IsType<LimitEmri>(karar.Emir);
        Assert.Equal(new EmirTaslagi("AAPL", EmirYonu.Al, EmirTuru.Limit, 5m, 340m), karar.Taslak);
        Assert.Equal(340m, emir.LimitFiyati);
        Assert.Equal(EmirYonu.Al, emir.Yon);
        Assert.Null(karar.Soru);
    }

    [Fact]
    public async Task FiyatsizCumle_PiyasaEmri_FiyatBos()
    {
        var karar = await AyiklaAsync("THYAO'dan 10 adet al");

        Assert.IsType<PiyasaEmri>(karar.Emir);
        Assert.Equal(EmirTuru.Piyasa, karar.Taslak!.Tur);
        Assert.Null(karar.Taslak.Fiyat);
        Assert.Equal(10m, karar.Taslak.Adet);
    }

    [Fact]
    public async Task DuserseSat_StopEmri()
    {
        var karar = await AyiklaAsync("THYAO 280'in altına düşerse 10 adet sat");

        var emir = Assert.IsType<StopEmri>(karar.Emir);
        Assert.Equal(EmirYonu.Sat, emir.Yon);
        Assert.Equal(280m, emir.StopFiyati);
    }

    [Theory]
    [InlineData("NVDA 150 dolara düşerse 3 adet al", "Limit")]   // daha iyi fiyat beklemek
    [InlineData("MSFT 500 dolara çıkarsa 2 adet al", "Stop")]     // yükselişi kaçırmamak
    [InlineData("GARAN 150 TL'ye çıkarsa 20 adet sat", "Limit")]
    [InlineData("1.250,50 liradan 3 adet ASELS sat", "Limit")]
    public async Task KosulluCumle_TuruKurallaraGoreBelirlenir(string cumle, string beklenenTur)
    {
        var karar = await AyiklaAsync(cumle);

        Assert.True(karar.Gecerli, karar.Soru);
        Assert.Equal(Enum.Parse<EmirTuru>(beklenenTur), karar.Taslak!.Tur);
        Assert.Equal(beklenenTur == "Limit" ? typeof(LimitEmri) : typeof(StopEmri), karar.Emir!.GetType());
    }

    [Fact]
    public async Task TurkceBinlikFiyat_DogruOkunur()
    {
        var karar = await AyiklaAsync("1.250,50 liradan 3 adet ASELS sat");
        Assert.Equal(1250.50m, karar.Taslak!.Fiyat);
    }

    [Theory]
    [InlineData("Piyasa", typeof(PiyasaEmri))]
    [InlineData("Limit", typeof(LimitEmri))]
    [InlineData("Stop", typeof(StopEmri))]
    public async Task ModelJsonu_UcTurDogruAltSinifaCevrilir(string tur, Type beklenen)
    {
        var karar = await AyiklaAsync("x", Json("MSFT", "Sat", tur, 3, tur == "Piyasa" ? null : 400m));

        Assert.IsType(beklenen, karar.Emir);
        Assert.Equal(EmirYonu.Sat, karar.Emir!.Yon);
    }

    // ================= Doğrulama: model ne derse desin C# karar verir =================

    [Fact]
    public async Task KatalogdaOlmayanSembol_Reddedilir_MevcutSembollerOnerilir()
    {
        var karar = await AyiklaAsync("5 adet BTC al", Json("BTC", "Al", "Piyasa", 5, null));

        Assert.False(karar.Gecerli);
        Assert.Null(karar.Emir);
        Assert.Contains("\"BTC\"", karar.Soru);
        Assert.Contains("AAPL", karar.Soru);
        Assert.Contains("THYAO", karar.Soru);
        Assert.Contains("USDTRY", karar.Soru);
    }

    [Theory]
    [InlineData(-5, "sıfırdan büyük")]
    [InlineData(0, "sıfırdan büyük")]
    [InlineData(2.5, "tam sayı")]
    [InlineData(2_000_000_000, "çok büyük")]
    public async Task GecersizAdet_EmirOlusturulmaz_MevcutKuralMesaji(decimal adet, string beklenen)
    {
        var karar = await AyiklaAsync("x", Json("AAPL", "Al", "Piyasa", adet, null));

        Assert.Null(karar.Taslak);
        Assert.Null(karar.Emir);
        Assert.Contains(beklenen, karar.Soru);
        // Mesaj Domain'deki kuralın kendisinden gelir (yeni kural yazılmadı).
        Assert.Contains(Emir.AdetHatasi(Katalog.First(v => v.Sembol == "AAPL"), adet)!, karar.Soru);
    }

    [Fact]
    public async Task DovizdeKesirliAdet_Gecerli()
    {
        var karar = await AyiklaAsync("x", Json("USDTRY", "Al", "Piyasa", 150.5m, null));
        Assert.True(karar.Gecerli, karar.Soru);
    }

    [Fact]
    public async Task PiyasaEmrindeFiyat_EmirOlusturulmaz_LimitMiDiyeSorulur()
    {
        var karar = await AyiklaAsync("x", Json("AAPL", "Al", "Piyasa", 5, 340m));

        Assert.Null(karar.Emir);
        Assert.Contains("limit emri mi", karar.Soru);
    }

    [Theory]
    [InlineData("Limit")]
    [InlineData("Stop")]
    public async Task LimitStopFiyatsiz_FiyatSorulur(string tur)
    {
        var karar = await AyiklaAsync("x", Json("AAPL", "Al", tur, 5, null));

        Assert.Null(karar.Emir);
        Assert.Contains($"{tur} emri için fiyat gerekli", karar.Soru);
    }

    [Fact]
    public async Task NegatifFiyat_MevcutKuralMesaji()
    {
        var karar = await AyiklaAsync("x", Json("AAPL", "Al", "Limit", 5, -340m));

        Assert.Null(karar.Emir);
        Assert.Contains("Limit fiyatı sıfırdan büyük olmalı.", karar.Soru);
    }

    [Fact]
    public async Task EksikAlanlar_EmirOlusturulmaz_HepsiTekSeferdeSorulur()
    {
        var karar = await AyiklaAsync("x", Json("AAPL", null, null, null, null));

        Assert.Null(karar.Taslak);
        Assert.Null(karar.Emir);
        Assert.Contains("alış mı yoksa satış mı", karar.Soru);
        Assert.Contains("Kaç adet AAPL", karar.Soru);
        Assert.Contains("Emir türünü anlayamadım", karar.Soru);
    }

    [Fact]
    public async Task AdetsizCumle_KacAdetSorulur()
    {
        var karar = await AyiklaAsync("AAPL al");

        Assert.Null(karar.Emir);
        Assert.Contains("Kaç adet AAPL almak", karar.Soru);
    }

    [Fact]
    public async Task SembolsuzCumle_HangiVarlikSorulur()
    {
        var karar = await AyiklaAsync("5 adet al");

        Assert.Null(karar.Emir);
        Assert.Contains("Hangi varlık", karar.Soru);
    }

    [Theory]
    [InlineData("Üzgünüm, anlayamadım.")]                                  // serbest metin
    [InlineData("""{"sembol":"AAPL","adet":"beş"}""")]                     // sayı değil
    [InlineData("""{"sembol":"AAPL","yon":"1","emirTuru":"0","adet":5}""")]  // enum yerine sayı
    [InlineData("")]
    public async Task BozukModelYaniti_EmirOlusturulmaz_Sorulur(string yanit)
    {
        var karar = await AyiklaAsync("x", yanit);

        Assert.Null(karar.Emir);
        Assert.NotNull(karar.Soru);
    }

    [Fact]
    public void JsonuCoz_KodBloguIcindekiJsonuOkur()
    {
        var ham = EmirTaslagiAyiklayici.JsonuCoz("```json\n{\"sembol\":\"aapl\",\"yon\":\"al\",\"emirTuru\":\"limit\",\"adet\":\"5\",\"fiyat\":340}\n```");

        Assert.Equal(new HamEmirTaslagi("aapl", "al", "limit", 5m, 340m), ham);
    }

    [Fact]
    public async Task KucukHarfVeBosluklu_AlanlarKabulEdilir()
    {
        var karar = await AyiklaAsync("x", """{"sembol":" aapl ","yon":"al","emirTuru":"LIMIT","adet":5,"fiyat":340}""");

        Assert.IsType<LimitEmri>(karar.Emir);
        Assert.Equal("AAPL", karar.Taslak!.Sembol);
    }

    [Fact]
    public void Talimat_KatalogdakiSembolleriIcerir()
    {
        string talimat = EmirTaslagiAyiklayici.Talimat(Katalog);

        Assert.All(Katalog, v => Assert.Contains(v.Sembol, talimat));
        Assert.Contains("ASLA tahmin etme", talimat);
    }
}
