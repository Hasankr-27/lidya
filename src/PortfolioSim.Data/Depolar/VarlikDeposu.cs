using PortfolioSim.Data.Baglam;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Data.Depolar;

/// <summary>Varlıklara özel sorgular.</summary>
public class VarlikDeposu : VeriDeposu<Varlik>
{
    public VarlikDeposu(PortfolioSimContext baglam) : base(baglam)
    {
    }

    public Varlik? SembolIleGetir(string sembol) => Baglam.Varliklar.FirstOrDefault(v => v.Sembol == sembol);

    /// <summary>Varlık herhangi bir emir, pozisyon veya işlemde geçiyor mu?</summary>
    public bool KullaniliyorMu(int varlikId) =>
        Baglam.Emirler.Any(e => e.VarlikId == varlikId)
        || Baglam.Pozisyonlar.Any(p => p.VarlikId == varlikId)
        || Baglam.Islemler.Any(i => i.VarlikId == varlikId);
}
