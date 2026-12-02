using PortfolioSim.Business.Gorunum;
using PortfolioSim.Business.Sirket;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>Asistanın bir varlık için özet istemesi: hangi sembol, kullanıcı adet yazdıysa kaç adet.</summary>
public sealed record VarlikOzetiIstegi(string Sembol, decimal? Adet);

/// <summary>
/// Bir varlık için hazırlanan veri: modele sistem bağlamı olarak giden metin ve arayüzde ayrıca listelenen haberler.
/// </summary>
/// <param name="Metin">VarlikOzetiUreticisi'nin ürettiği metin (başlığı <see cref="VarlikOzetiUreticisi.Baslik"/>).</param>
/// <param name="Haberler">Son haber başlıkları (kaynak ve tarihiyle); yoksa boş.</param>
/// <param name="Kart">Koddan hesaplanan görünüm kartı; arayüz bunu ayrı bir kart olarak çizer.</param>
public sealed record VarlikDegerlendirmesi(string Sembol, string Metin, IReadOnlyList<HaberBasligi>? Haberler = null,
    GorunumKarti? Kart = null);
