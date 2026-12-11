using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>Doğal dille verilen emrin türü. Her biri Domain'de ayrı bir Emir alt sınıfına karşılık gelir.</summary>
public enum EmirTuru
{
    /// <summary>Hemen, güncel fiyattan → <see cref="PiyasaEmri"/>.</summary>
    Piyasa,

    /// <summary>Belirlenen fiyattan ya da daha iyisinden → <see cref="LimitEmri"/>.</summary>
    Limit,

    /// <summary>Fiyat bir seviyeyi geçince devreye girer (koruma) → <see cref="StopEmri"/>.</summary>
    Stop,
}

/// <summary>
/// Modelin döndürdüğü JSON'un ham hâli. Hiçbir alana güvenilmez: hepsi boş, eksik ya da tutarsız olabilir.
/// Doğrulama <see cref="EmirTaslagiAyiklayici.Dogrula"/>'da yapılır.
/// </summary>
public sealed record HamEmirTaslagi(string? Sembol, string? Yon, string? EmirTuru, decimal? Adet, decimal? Fiyat);

/// <summary>
/// Doğrulanmış emir taslağı. VERİTABANINA YAZILMAZ; kullanıcı onaylarsa yalnızca emir formunu doldurmak için kullanılır.
/// </summary>
/// <param name="Fiyat">Limit/stop fiyatı, varlığın kendi para biriminde. Piyasa emrinde her zaman null.</param>
public sealed record EmirTaslagi(string Sembol, EmirYonu Yon, EmirTuru Tur, decimal Adet, decimal? Fiyat)
{
    /// <summary>
    /// Taslağın karşılığı olan Emir nesnesini üretir: türüne göre DOĞRU ALT SINIF (çok biçimlilik).
    ///   Piyasa → PiyasaEmri, Limit → LimitEmri, Stop → StopEmri.
    /// Kurallar (adet &gt; 0, hissede tam adet, üst sınır, fiyat &gt; 0) yeni yazılmaz: emrin kendi constructor'ı
    /// kontrol eder ve uymazsa GecersizEmirException fırlatır. Üretilen nesne hiçbir depoya eklenmez.
    /// </summary>
    public Emir EmirOlustur(Hesap hesap, Varlik varlik) => Tur switch
    {
        EmirTuru.Piyasa => new PiyasaEmri(hesap, varlik, Yon, Adet),
        EmirTuru.Limit => new LimitEmri(hesap, varlik, Yon, Adet, Fiyat ?? 0m),   // fiyat yoksa constructor reddeder
        EmirTuru.Stop => new StopEmri(hesap, varlik, Yon, Adet, Fiyat ?? 0m),
        _ => throw new ArgumentOutOfRangeException(nameof(Tur), Tur, "Bilinmeyen emir türü."),
    };
}

/// <summary>
/// Doğrulamanın sonucu: ya geçerli bir taslak (ve onun Emir nesnesi) ya da kullanıcıya sorulacak soru.
/// İkisi aynı anda dolu olmaz.
/// </summary>
/// <param name="Emir">Taslaktan üretilen Emir alt sınıfı (kaydedilmemiş); yalnızca tahmin için kullanılır.</param>
/// <param name="Soru">Neyin anlaşılamadığını söyleyen ve kullanıcıya soran Türkçe metin.</param>
public sealed record EmirTaslagiKarari(EmirTaslagi? Taslak, Emir? Emir, string? Soru)
{
    public bool Gecerli => Taslak is not null;

    public static EmirTaslagiKarari Sor(string soru) => new(null, null, soru);
}
