using PortfolioSim.Business.Kur;

namespace PortfolioSim.Business.Fiyat;

/// <summary>
/// Uygulamanın fiyat ve kur kaynaklarını tek yerde kurar; arayüz ve konsol demosu aynı kurulumu kullanır
/// (iş mantığı arayüze yazılmaz).
///
///   Piyasa.ABD   → FinnhubFiyatSaglayici (anahtar varsa) + simüle gün içi hareket
///   Piyasa.Doviz → DovizFiyatSaglayici (TCMB günlük kuru) + simüle gün içi hareket
///   Piyasa.BIST  → simülasyon (gerçek kaynak bağlı değil)
///   Kur çevirisi → TCMB kuru, alınamazsa simüle kur (YedekliKurServisi)
///   Şirket verisi (asistan) → FinnhubSirketVerisiKaynagi, yalnızca Piyasa.ABD
///
/// Gerçek kaynaklardan biri hata verirse BilesikFiyatSaglayici o varlığı simülasyondan fiyatlar ve
/// kullanılan kaynağı günlüğe yazar. FINNHUB_API_KEY tanımlı değilse Finnhub hiç kaydedilmez:
/// ABD hisseleri sessizce simülasyondan gelir, uygulama çökmez.
/// </summary>
public sealed class VeriKaynaklari
{
    public SimuleFiyatSaglayici Piyasa { get; }

    /// <summary>Günlük resmi kur servisi (varsayılan TCMB). Açılışta KurlariGetirAsync ile yüklenir.</summary>
    public GunlukKurServisiTemel GunlukKur { get; }

    /// <summary>Kur çevirisi: önce günlük kur, alınamazsa simülasyon.</summary>
    public YedekliKurServisi KurServisi { get; }

    /// <summary>Emir motoru ve portföy hesaplayıcının kullandığı fiyat kaynağı.</summary>
    public BilesikFiyatSaglayici Fiyatlar { get; }

    /// <summary>
    /// ABD hisseleri için şirket verisi (haber, analist, temel; Finnhub). Anahtar yoksa da kurulur: istek atmaz,
    /// her uç "anahtar tanımlı değil" döner ve asistan bu veriye ulaşamadığını söyler.
    /// </summary>
    public Sirket.ISirketVerisiKaynagi SirketVerisi { get; }

    /// <summary>Finnhub sağlayıcısı; anahtar yoksa null.</summary>
    public FinnhubFiyatSaglayici? Finnhub { get; }

    private VeriKaynaklari(SimuleFiyatSaglayici piyasa, GunlukKurServisiTemel gunlukKur, FinnhubFiyatSaglayici? finnhub,
        Sirket.ISirketVerisiKaynagi sirketVerisi, AykiriFiyatFiltresi aykiriFiltre, Gunluk.IUygulamaGunlugu? gunluk)
    {
        Piyasa = piyasa;
        GunlukKur = gunlukKur;
        Finnhub = finnhub;
        SirketVerisi = sirketVerisi;
        KurServisi = new YedekliKurServisi(gunlukKur, new SimuleKurServisi(piyasa));

        Fiyatlar = new BilesikFiyatSaglayici(yedekSaglayici: piyasa, aykiriFiltre, gunluk);   // kayıtsız piyasa (BIST) ve hatalarda simülasyon
        Fiyatlar.SaglayiciKaydet(Domain.Enums.Piyasa.Doviz, new DovizFiyatSaglayici(gunlukKur, piyasa));
        if (finnhub is not null)
            Fiyatlar.SaglayiciKaydet(Domain.Enums.Piyasa.ABD, finnhub);
    }

    /// <param name="http">Tüm gerçek kaynakların ortak HTTP istemcisi.</param>
    /// <param name="piyasa">Simüle piyasa (gün içi hareket ve yedek fiyatlar).</param>
    /// <param name="kurOnbellegi">Son başarılı kurun saklandığı yer (veritabanı). Verilmezse sadece bellek.</param>
    /// <param name="finnhubAnahtari">Finnhub anahtarı; null ise ABD hisseleri simülasyondan gelir. Bkz. FinnhubFiyatSaglayici.AnahtariOku.</param>
    /// <param name="gunlukKur">
    /// Kur servisi; verilmezse TcmbKurServisi. Örneğin new FrankfurterKurServisi(http) verilebilir:
    /// ikisi de GunlukKurServisiTemel olduğu için başka hiçbir şey değişmez (çok biçimlilik).
    /// </param>
    /// <param name="kapaliUclar">
    /// Planda kapalı API uçlarının kaydı (uygulamada VeritabaniKapaliUcKaydi: kapanıp açılsa da hatırlanır);
    /// verilmezse yalnızca bellekte.
    /// </param>
    /// <param name="aykiriAyarlar">Aykırı fiyat eşiği ve onay sayısı; verilmezse %10 ve 3 (bkz. AykiriFiyatFiltresi).</param>
    /// <param name="gunluk">Yedeğe düşme ve aykırı fiyat olaylarının yazılacağı kalıcı günlük (yoksa yalnızca bellekte).</param>
    public static VeriKaynaklari Kur(HttpClient http, SimuleFiyatSaglayici piyasa, IKurOnbellegi? kurOnbellegi,
        string? finnhubAnahtari, GunlukKurServisiTemel? gunlukKur = null, TimeProvider? zaman = null,
        Servisler.KapaliUcKaydi? kapaliUclar = null,
        AykiriFiyatAyarlari? aykiriAyarlar = null, Gunluk.IUygulamaGunlugu? gunluk = null)
    {
        gunlukKur ??= new TcmbKurServisi(http, kurOnbellegi, zaman);

        var finnhub = string.IsNullOrWhiteSpace(finnhubAnahtari)
            ? null
            : new FinnhubFiyatSaglayici(http, piyasa, finnhubAnahtari, zaman);

        return new VeriKaynaklari(piyasa, gunlukKur, finnhub, new Sirket.FinnhubSirketVerisiKaynagi(http, finnhubAnahtari, zaman,
            kapaliUclar: kapaliUclar), new AykiriFiyatFiltresi(aykiriAyarlar), gunluk);
    }
}
