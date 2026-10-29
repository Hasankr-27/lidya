using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Business.Kur;

/// <summary>Para birimleri arasında çeviri sözleşmesi. İleride gerçek kur API'si (Frankfurter vb.) de bunu uygular.</summary>
public interface IKurServisi
{
    decimal Cevir(decimal tutar, ParaBirimi kaynak, ParaBirimi hedef);
}
