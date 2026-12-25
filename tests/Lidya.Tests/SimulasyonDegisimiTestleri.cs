using Lidya.Business.Motor;
using Lidya.Business.YapayZeka;
using Lidya.Data.Baglam;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;

namespace Lidya.Tests;

/// <summary>
/// Simülasyon değişince asistan sıfırlanır: Gemini'ye eski konuşma gitmez, beklenen eski cevap geçmişe eklenmez ve
/// bir simülasyonda hazırlanan emir taslağı başka bir simülasyonda forma aktarılamaz. İnternete çıkılmaz.
/// </summary>
public sealed class SimulasyonDegisimiTestleri : IDisposable
{
    private const decimal Komisyon = 0.001m;

    /// <summary>Her çağrıda modele giden talimatı ve geçmişi kaydeder.</summary>
    private sealed class KaydedenServis : IYapayZekaServisi
    {
        public string AktifKaynak => "Kaydeden";
        public List<(string Talimat, List<SohbetMesaji> Gecmis)> Cagrilar { get; } = new();

        /// <summary>Doluysa cevap bu görev tamamlanınca döner (cevap beklenirken simülasyon değiştirmek için).</summary>
        public TaskCompletionSource<string>? Bekletici { get; set; }

        public Task<string> CevapUretAsync(string sistemTalimati, List<SohbetMesaji> gecmis, string kullaniciMesaji, CancellationToken iptal)
        {
            Cagrilar.Add((sistemTalimati, gecmis.ToList()));
            return Bekletici?.Task ?? Task.FromResult("tamam");
        }
    }

    private readonly BellekVeriTabani _vt = new();
    private readonly LidyaContext _baglam;
    private readonly TestServisleri _s;
    private readonly Hesap _birinci;
    private readonly Hesap _ikinci;
    private int _aktifHesapId;

    public SimulasyonDegisimiTestleri()
    {
        var fiyatlar = new SahteFiyatSaglayici();
        fiyatlar.FiyatBelirle("AAPL", 235.65m);
        _baglam = _vt.YeniBaglam();
        _s = new TestServisleri(_baglam, new EmirMotoru(fiyatlar, Ornek.Kur(40m), Komisyon));
        foreach (var v in VarlikKatalogu.Olustur())
            _s.Varliklar.Ekle(v);
        _birinci = _s.Hesaplar.Olustur("Birinci");
        _s.Hesaplar.ParaYatir(_birinci.Id, 100_000m);
        _ikinci = _s.Hesaplar.Olustur("İkinci");
        _s.Hesaplar.ParaYatir(_ikinci.Id, 100_000m);
        _aktifHesapId = _birinci.Id;
    }

    public void Dispose()
    {
        _baglam.Dispose();
        _vt.Dispose();
    }

    /// <summary>Portföy özeti ve emir ortamı her zaman o an AKTİF olan simülasyondan gelir (AnaForm'daki gibi).</summary>
    private AsistanServisi Asistan(IYapayZekaServisi model)
    {
        var taslaklar = new DogalDilEmirServisi(new SahteYapayZekaServisi(Komisyon), _ =>
            Task.FromResult<EmirOrtami?>(EmirOrtami.Olustur(_s.Hesaplar, _s.Varliklar, _s.Emirler, _aktifHesapId)));
        return new AsistanServisi(model, "TALIMAT",
            portfoyOzetiKaynagi: _ => Task.FromResult<string?>($"PORTFÖY: {_s.Hesaplar.Getir(_aktifHesapId).Ad}"),
            emirTaslaklari: taslaklar);
    }

    private void SimulasyonaGec(Hesap hesap, AsistanServisi asistan)
    {
        _aktifHesapId = hesap.Id;
        asistan.SimulasyonDegisti();
    }

    [Fact]
    public async Task SimulasyonDegisince_GeminiyeEskiKonusmaGitmez_YeniPortfoyKullanilir()
    {
        var model = new KaydedenServis();
        var asistan = Asistan(model);
        await asistan.SorAsync("Nakit oranım ne?");
        await asistan.SorAsync("Bakiyem ne kadar?");
        Assert.Equal(2, model.Cagrilar[1].Gecmis.Count);   // aynı simülasyonda önceki soru-cevap bağlamda

        SimulasyonaGec(_ikinci, asistan);
        Assert.Empty(asistan.Gecmis);
        Assert.Empty(asistan.BaglamMesajlari());

        await asistan.SorAsync("Nakit oranım ne?");
        var ilkCagri = model.Cagrilar[^1];
        Assert.Empty(ilkCagri.Gecmis);                      // eski simülasyonun konuşması modele gitmedi
        Assert.Contains("PORTFÖY: İkinci", ilkCagri.Talimat);
        Assert.DoesNotContain("Birinci", ilkCagri.Talimat);
    }

    [Fact]
    public async Task CevapBeklenirkenSimulasyonDegisirse_EskiCevapGecmiseEklenmez()
    {
        var model = new KaydedenServis { Bekletici = new TaskCompletionSource<string>() };
        var asistan = Asistan(model);

        var bekleyen = asistan.SorAsync("Nakit oranım ne?");
        SimulasyonaGec(_ikinci, asistan);
        model.Bekletici.SetResult("Birinci simülasyonun cevabı");

        await Assert.ThrowsAsync<SohbetSifirlandiException>(() => bekleyen);
        Assert.Empty(asistan.Gecmis);
    }

    [Fact]
    public async Task EmirTaslagi_BaskaSimulasyondaFormaAktarilamaz()
    {
        var asistan = Asistan(new KaydedenServis());
        var cevap = await asistan.SorAsync("AAPL'yi 340 dolardan 5 adet al");
        var sonuc = Assert.IsType<EmirTaslagiSonucu>(cevap.EmirTaslagi);
        Assert.True(sonuc.OnayBekliyor);
        Assert.Equal(_birinci.Id, sonuc.HesapId);
        sonuc.FormaAktarimiDogrula(_birinci.Id);           // hazırlandığı simülasyonda aktarılabilir

        SimulasyonaGec(_ikinci, asistan);

        var hata = Assert.Throws<GecersizEmirException>(() => sonuc.FormaAktarimiDogrula(_ikinci.Id));
        Assert.Equal(EmirTaslagiSonucu.BaskaSimulasyonMesaji, hata.Message);

        // Yeni simülasyonda yazılan aynı cümle yeni simülasyona ait bir taslak üretir.
        var yeni = (await asistan.SorAsync("AAPL'yi 340 dolardan 5 adet al")).EmirTaslagi!;
        Assert.Equal(_ikinci.Id, yeni.HesapId);
        yeni.FormaAktarimiDogrula(_ikinci.Id);
    }

    [Fact]
    public void SoruOlanSonuc_FormaAktarilamaz()
    {
        var soru = EmirTaslagiSonucu.Sor("Kaç adet?");
        Assert.Throws<GecersizEmirException>(() => soru.FormaAktarimiDogrula(_birinci.Id));
    }
}
