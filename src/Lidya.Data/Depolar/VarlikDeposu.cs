using Lidya.Data.Baglam;
using Lidya.Domain.Modeller;

namespace Lidya.Data.Depolar;

/// <summary>Varlıklara özel sorgular.</summary>
public class VarlikDeposu : VeriDeposu<Varlik>
{
    public VarlikDeposu(LidyaContext baglam) : base(baglam)
    {
    }

    public Varlik? SembolIleGetir(string sembol) => Baglam.Varliklar.FirstOrDefault(v => v.Sembol == sembol);

    /// <summary>Varlık herhangi bir emir, pozisyon veya işlemde geçiyor mu?</summary>
    public bool KullaniliyorMu(int varlikId) =>
        Baglam.Emirler.Any(e => e.VarlikId == varlikId)
        || Baglam.Pozisyonlar.Any(p => p.VarlikId == varlikId)
        || Baglam.Islemler.Any(i => i.VarlikId == varlikId);
}
