using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Business.Kur;

/// <summary>Elle verilen sabit kurlarla çalışır. Testlerde sonucun önceden bilinmesi için kullanılır.</summary>
public class SabitKurServisi : KurServisiTemel
{
    private readonly Dictionary<ParaBirimi, decimal> _tlKurlari;

    /// <param name="tlKurlari">Para birimi → 1 biriminin TL karşılığı (örn. USD → 40).</param>
    public SabitKurServisi(IDictionary<ParaBirimi, decimal> tlKurlari)
    {
        _tlKurlari = new Dictionary<ParaBirimi, decimal>(tlKurlari);
    }

    protected override decimal TlKuruGetir(ParaBirimi paraBirimi) =>
        _tlKurlari.TryGetValue(paraBirimi, out var kur) ? kur : throw new KurBulunamadiException(paraBirimi);
}
