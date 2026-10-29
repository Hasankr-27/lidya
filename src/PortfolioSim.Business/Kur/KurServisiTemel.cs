using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Business.Kur;

/// <summary>
/// Kur servislerinin ortak atası (soyut). Çeviri formülü burada bir kez yazılır;
/// alt sınıflar sadece "1 birim X kaç TL?" sorusunu cevaplar (şablon metod deseni).
/// </summary>
public abstract class KurServisiTemel : IKurServisi
{
    public decimal Cevir(decimal tutar, ParaBirimi kaynak, ParaBirimi hedef)
    {
        if (kaynak == hedef)
            return tutar;

        // Önce TL'ye, sonra hedef para birimine: tutar × (kaynak/TRY) ÷ (hedef/TRY)
        return tutar * TlKarsiligi(kaynak) / TlKarsiligi(hedef);
    }

    /// <summary>1 birim para biriminin TL karşılığı. TRY için 1 döner.</summary>
    protected decimal TlKarsiligi(ParaBirimi paraBirimi) =>
        paraBirimi == ParaBirimi.TRY ? 1m : TlKuruGetir(paraBirimi);

    /// <summary>Alt sınıfın kuru nereden aldığı (sabit tablo, simülasyon, API...).</summary>
    protected abstract decimal TlKuruGetir(ParaBirimi paraBirimi);
}
