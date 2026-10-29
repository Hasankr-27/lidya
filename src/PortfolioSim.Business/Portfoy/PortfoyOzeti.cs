using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Business.Portfoy;

/// <summary>Tek bir pozisyonun anlık değeri. Fiyat varlığın, diğer tutarlar hesabın para birimindedir.</summary>
public record PozisyonDegeri(
    string Sembol,
    decimal Adet,
    decimal GuncelFiyat,
    ParaBirimi FiyatParaBirimi,
    decimal OrtalamaMaliyet,
    decimal Maliyet,
    decimal GuncelDeger,
    decimal KarZarar,
    decimal KarZararYuzdesi);

/// <summary>Hesabın tamamının özeti; tüm tutarlar hesap para biriminde.</summary>
public record PortfoyOzeti(
    ParaBirimi ParaBirimi,
    decimal Nakit,
    IReadOnlyList<PozisyonDegeri> Pozisyonlar,
    decimal ToplamMaliyet,
    decimal ToplamPozisyonDegeri,
    decimal ToplamKarZarar)
{
    /// <summary>Nakit + pozisyonların güncel değeri.</summary>
    public decimal ToplamDeger => Nakit + ToplamPozisyonDegeri;
}
