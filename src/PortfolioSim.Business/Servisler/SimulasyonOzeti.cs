using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Business.Servisler;

/// <summary>
/// "Simülasyonlar" listesindeki bir satır. Tutarlar hesabın para birimindedir.
/// </summary>
/// <param name="OlusturmaZamani">UTC.</param>
/// <param name="PortfoyDegeri">Nakit + pozisyonların güncel değeri; fiyat alınamadıysa null.</param>
public record SimulasyonOzeti(
    int Id,
    string Ad,
    DateTime OlusturmaZamani,
    ParaBirimi ParaBirimi,
    decimal Nakit,
    decimal? PortfoyDegeri,
    int IslemSayisi);
