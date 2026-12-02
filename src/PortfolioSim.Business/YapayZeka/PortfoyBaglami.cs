using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Asistana gönderilecek portföy bilgisinin SAYI hâli. Bütün hesaplar burada, C# tarafında yapılır;
/// modele hazır sayılar metin olarak verilir (bkz. PortfoyOzetiUreticisi.MetneCevir). Model hesap yapmaz.
/// Yüzdeler toplam portföy değerine (nakit dahil) göredir ve 1 basamağa yuvarlanır.
/// Tutarlar hesap para birimindedir; yalnızca birim fiyatlar ve emir seviyeleri varlığın kendi para birimindedir.
/// </summary>
public sealed record PortfoyBaglami(
    string HesapAdi,
    ParaBirimi ParaBirimi,
    decimal Nakit,
    decimal NakitOrani,
    decimal PozisyonDegeri,
    decimal ToplamDeger,
    decimal ToplamMaliyet,
    decimal ToplamKarZarar,
    decimal ToplamKarZararYuzdesi,
    IReadOnlyList<PozisyonOzeti> Pozisyonlar,
    IReadOnlyDictionary<Piyasa, decimal> PiyasaDagilimi,
    PozisyonOzeti? EnBuyukPozisyon,
    IReadOnlyList<BekleyenEmirOzeti> BekleyenEmirler,
    IReadOnlyList<SonIslemOzeti> SonIslemler);

/// <param name="OrtalamaMaliyet">Hesap para biriminde.</param>
/// <param name="GuncelFiyat">Varlığın para biriminde (<paramref name="FiyatParaBirimi"/>).</param>
/// <param name="Agirlik">Pozisyonun toplam portföy değerindeki payı (%).</param>
public sealed record PozisyonOzeti(
    string Sembol,
    Piyasa Piyasa,
    decimal Adet,
    decimal OrtalamaMaliyet,
    decimal GuncelFiyat,
    ParaBirimi FiyatParaBirimi,
    decimal GuncelDeger,
    decimal KarZarar,
    decimal KarZararYuzdesi,
    decimal Agirlik);

/// <param name="Seviye">Limit/stop fiyatı (varlığın para biriminde); piyasa emrinde null.</param>
/// <param name="UzaklikYuzdesi">Güncel fiyattan seviyeye uzaklık (%); fiyat bilinmiyorsa null.</param>
public sealed record BekleyenEmirOzeti(
    string Tur,
    string Sembol,
    EmirYonu Yon,
    decimal Adet,
    decimal? Seviye,
    ParaBirimi ParaBirimi,
    decimal? GuncelFiyat,
    decimal? UzaklikYuzdesi);

/// <param name="Zaman">Yerel saat.</param>
/// <param name="Fiyat">Varlığın para biriminde.</param>
public sealed record SonIslemOzeti(DateTime Zaman, string Sembol, EmirYonu Yon, decimal Adet, decimal Fiyat, ParaBirimi ParaBirimi);
