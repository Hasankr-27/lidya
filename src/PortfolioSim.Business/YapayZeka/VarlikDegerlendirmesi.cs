namespace PortfolioSim.Business.YapayZeka;

/// <summary>Asistanın bir varlık için özet istemesi: hangi sembol, kullanıcı adet yazdıysa kaç adet.</summary>
public sealed record VarlikOzetiIstegi(string Sembol, decimal? Adet);

/// <summary>
/// Bir varlık için hazırlanan veri: modele sistem bağlamı olarak giden metin.
/// </summary>
/// <param name="Metin">VarlikOzetiUreticisi'nin ürettiği metin (başlığı <see cref="VarlikOzetiUreticisi.Baslik"/>).</param>
public sealed record VarlikDegerlendirmesi(string Sembol, string Metin);
