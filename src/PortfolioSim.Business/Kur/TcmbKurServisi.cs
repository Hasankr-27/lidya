using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Business.Kur;

/// <summary>
/// VARSAYILAN kur servisi: Türkiye Cumhuriyet Merkez Bankası'nın resmi günlük kurlarını doğrudan TCMB'den çeker.
/// Uç: https://www.tcmb.gov.tr/kurlar/today.xml (ücretsiz, API anahtarı gerekmez).
///
/// Yayın takvimi: TCMB kurları iş günlerinde günde bir kez, saat 15:30'dan sonra günceller. Hafta sonu ve
/// tatillerde today.xml son iş gününün kurunu verir ya da hiç gelmeyebilir; o durumda son başarılı kur
/// (bellek veya veritabanı önbelleği) kullanılır.
///
/// Önbellek: uygulama açılışında bir kez çekilir, sonra en fazla saatte bir tazelenir. Fiyat akışının
/// her adımında istek atılmaz.
///
/// Hata (ağ, zaman aşımı, HTTP hatası, bozuk XML) ve önbellekte de kur yoksa KurBulunamadiException fırlar;
/// çağıran taraf simülasyona düşer.
/// </summary>
public class TcmbKurServisi : GunlukKurServisiTemel
{
    public const string Ad = "TCMB";
    public static readonly Uri VarsayilanAdres = new("https://www.tcmb.gov.tr/kurlar/today.xml");

    /// <summary>Bellekteki kur bu süreden eskiyse TCMB'den yeniden çekilir.</summary>
    public static readonly TimeSpan TazelemeAraligi = TimeSpan.FromHours(1);

    private readonly Uri _adres;

    public override string KaynakAdi => Ad;

    /// <param name="http">İstekleri gönderen istemci. Testlerde sahte bir HttpMessageHandler ile kurulur.</param>
    /// <param name="onbellek">Son başarılı kurun saklandığı yer (veritabanı). Verilmezse sadece bellek.</param>
    /// <param name="zaman">"Şimdi" nedir? Testlerde sabit zaman verilir.</param>
    /// <param name="zamanAsimi">İsteğin en fazla bekleme süresi (varsayılan 10 sn).</param>
    public TcmbKurServisi(HttpClient http, IKurOnbellegi? onbellek = null, TimeProvider? zaman = null,
        Uri? adres = null, TimeSpan? zamanAsimi = null)
        : base(http, onbellek, zaman, zamanAsimi)
    {
        _adres = adres ?? VarsayilanAdres;
    }

    /// <summary>Saatte bir tazelenir: son 1 saat içinde çekilen kur tazedir.</summary>
    protected override bool TazeMi(DateTime cekilmeZamani, DateTime simdi) => simdi - cekilmeZamani < TazelemeAraligi;

    /// <summary>Açılışta her zaman TCMB'den bir kez çekilir; veritabanındaki kur sadece hata anında yedektir.</summary>
    protected override bool KaliciOnbellekTazeSayilir => false;

    protected override async Task<GunlukKurlar> KaynaktanCekAsync(CancellationToken iptal)
    {
        string xml = await MetinGetirAsync(_adres, iptal);
        return XmlCozumle(xml, Zaman.GetUtcNow().UtcDateTime);
    }

    /// <summary>
    /// TCMB kur XML'ini okur (today.xml ve arşiv dosyaları aynı biçimdedir). Beklenen biçim (kısaltılmış):
    /// <code>
    /// &lt;Tarih_Date Tarih="27.11.2026" Date="11/27/2026"&gt;
    ///   &lt;Currency CurrencyCode="USD"&gt;&lt;Unit&gt;1&lt;/Unit&gt;&lt;ForexBuying&gt;..&lt;/ForexBuying&gt;&lt;ForexSelling&gt;..&lt;/ForexSelling&gt;
    ///     &lt;BanknoteBuying&gt;..&lt;/BanknoteBuying&gt;&lt;BanknoteSelling&gt;..&lt;/BanknoteSelling&gt;&lt;/Currency&gt;
    ///   &lt;Currency CurrencyCode="JPY"&gt;&lt;Unit&gt;100&lt;/Unit&gt;...
    /// </code>
    /// </summary>
    public static GunlukKurlar XmlCozumle(string xml, DateTime cekilmeZamani)
    {
        XDocument belge;
        try
        {
            belge = XDocument.Parse(xml);
        }
        catch (XmlException ex)
        {
            throw new KurBulunamadiException(Ad, "yanıt geçerli XML değil", ex);
        }

        var kok = belge.Root;
        if (kok is null || !DateOnly.TryParseExact((string?)kok.Attribute("Tarih"), "dd.MM.yyyy",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var kurTarihi))
            throw new KurBulunamadiException(Ad, "XML'de kur tarihi (Tarih_Date/@Tarih) yok");

        var kurlar = new Dictionary<ParaBirimi, decimal>();
        foreach (var birim in DesteklenenBirimler)
        {
            var eleman = kok.Elements("Currency")
                .FirstOrDefault(c => string.Equals((string?)c.Attribute("CurrencyCode"), birim.ToString(), StringComparison.OrdinalIgnoreCase));
            if (eleman is null)
                throw new KurBulunamadiException(birim, $"{Ad} XML'inde {birim} yok");

            // REFERANS FİYAT KARARI: ForexSelling (Döviz Satış) kullanılır.
            // - Döviz (Forex) kurları elektronik işlemler içindir; Efektif (Banknote) kurları nakit içindir ve makası geniştir.
            // - Satış kuru, bankaların ve resmi işlemlerin (örn. vergi, gümrük) referans aldığı yaygın değerdir.
            // - Basit tutmak için alış/satış ortalaması yerine tek ve resmi bir değer seçildi.
            decimal kur = SayiOku(eleman, "ForexSelling", birim);

            // DİKKAT: Unit. Bazı para birimleri 100 birim üzerinden kote edilir (JPY genelde 100).
            // XML'deki değer "Unit birim kaç TL" demektir; 1 birimin TL karşılığı için Unit'e bölünür.
            // Bölmezsek Japon Yeni 100 kat pahalı çıkar.
            decimal birimAdedi = SayiOku(eleman, "Unit", birim);

            kurlar[birim] = kur / birimAdedi;
        }

        return new GunlukKurlar(kurTarihi, cekilmeZamani, Ad, kurlar);
    }

    /// <summary>
    /// Currency'nin alt elemanını (veya aynı adlı niteliğini) sayı olarak okur. TCMB ondalık ayırıcı olarak nokta kullanır.
    /// Boş, sayı olmayan veya sıfır/negatif değer kabul edilmez.
    /// </summary>
    private static decimal SayiOku(XElement currency, string ad, ParaBirimi birim)
    {
        string? metin = (string?)currency.Element(ad) ?? (string?)currency.Attribute(ad);
        if (!decimal.TryParse(metin, NumberStyles.Number, CultureInfo.InvariantCulture, out var deger) || deger <= 0)
            throw new KurBulunamadiException(birim, $"{Ad} XML'inde {ad} geçersiz: '{metin}'");
        return deger;
    }
}
