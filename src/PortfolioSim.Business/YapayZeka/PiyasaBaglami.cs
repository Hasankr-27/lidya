using PortfolioSim.Business.Gorunum;
using PortfolioSim.Business.Sirket;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Piyasa görünümü için bir varlığın ham girdisi (PiyasaGorunumuUreticisi.Hesapla bunları sayıya çevirir).
/// </summary>
/// <param name="GuncelFiyat">Güncel fiyat; alınamadıysa null.</param>
/// <param name="Gecmis">Varlığın fiyat kayıtları (sıra önemli değil).</param>
/// <param name="Analist">ABD hisselerinde analist ucu sonucu; kaynak yoksa null.</param>
public sealed record PiyasaGirdisi(Varlik Varlik, decimal? GuncelFiyat, IReadOnlyList<FiyatKaydi> Gecmis,
    UcSonucu<AnalistGorunumu>? Analist = null);

/// <summary>
/// Bir varlığın piyasa görünümündeki satırı. Eksik veri null'dır ve nedeni yanındaki "Eksik" alanında yazar;
/// metin bu nedenleri açıkça söyler, model boşluğu tahminle doldurmaz.
/// </summary>
/// <param name="GunlukDegisimYuzdesi">Önceki kapanışa göre; null ise <paramref name="GunlukEksik"/> nedeni söyler.</param>
/// <param name="Donem">Son 30 günün değişimi; null ise <paramref name="DonemEksik"/> nedeni söyler.</param>
/// <param name="Analist">ABD hisselerinde analist eğilimi ve sayıları; null ise <paramref name="AnalistEksik"/> nedeni söyler.</param>
public sealed record PiyasaVarligi(
    string Sembol,
    string Ad,
    Piyasa Piyasa,
    ParaBirimi ParaBirimi,
    decimal? GuncelFiyat,
    decimal? GunlukDegisimYuzdesi,
    string? GunlukEksik,
    DonemOzeti? Donem,
    string? DonemEksik,
    AnalistOzeti? Analist,
    string? AnalistEksik);

/// <summary>Sıralamadaki bir satır: sembol ve yüzde değişim.</summary>
public sealed record PiyasaHareketi(string Sembol, decimal DegisimYuzdesi);

/// <summary>Kullanıcının pozisyonu ve portföydeki payı (yüzde, nakit dahil toplam değere göre).</summary>
public sealed record PozisyonPayi(string Sembol, decimal Agirlik);

/// <summary>Kullanıcının aktif simülasyondaki durumu: nakit oranı ve pozisyonları.</summary>
public sealed record KullaniciDurumu(string HesapAdi, ParaBirimi ParaBirimi, decimal NakitOrani, IReadOnlyList<PozisyonPayi> Pozisyonlar);

/// <summary>Piyasa görünümünün tüm sayıları (hesaplar burada biter; metin yalnızca bunları yazar).</summary>
/// <param name="Kullanici">Aktif simülasyon yoksa ya da okunamadıysa null; nedeni <paramref name="KullaniciEksik"/>'te.</param>
public sealed record PiyasaBaglami(
    DateTime ZamanUtc,
    IReadOnlyList<PiyasaVarligi> Varliklar,
    IReadOnlyList<PiyasaHareketi> BugunYukselenler,
    IReadOnlyList<PiyasaHareketi> BugunDusenler,
    IReadOnlyList<PiyasaHareketi> DonemYukselenler,
    IReadOnlyList<PiyasaHareketi> DonemDusenler,
    KullaniciDurumu? Kullanici,
    string? KullaniciEksik);
