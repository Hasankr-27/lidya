using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Servisler;

/// <summary>Alınıp satılabilen varlıklar için CRUD.</summary>
public class VarlikServisi
{
    private readonly IVeriDeposu<Varlik> _varliklar;
    private readonly KayitBirimi _kayitBirimi;

    public VarlikServisi(IVeriDeposu<Varlik> varliklar, KayitBirimi kayitBirimi)
    {
        _varliklar = varliklar;
        _kayitBirimi = kayitBirimi;
    }

    // ---- Oluştur ----

    /// <summary>Aynı sembolden ikinci varlık eklenemez.</summary>
    public Varlik Ekle(Varlik varlik)
    {
        if (SembolVarMi(varlik.Sembol))
            throw new IslemReddedildiException($"{varlik.Sembol} zaten kayıtlı.");

        _kayitBirimi.TekSeferdeKaydet(() => _varliklar.Ekle(varlik));
        return varlik;
    }

    // ---- Oku ----

    public IReadOnlyList<Varlik> Listele() => _varliklar.Listele().OrderBy(v => v.Piyasa).ThenBy(v => v.Sembol).ToList();

    public Varlik SembolIleGetir(string sembol)
    {
        string aranan = sembol.Trim().ToUpperInvariant();
        return _varliklar.Listele().FirstOrDefault(v => v.Sembol == aranan)
            ?? throw new KayitBulunamadiException("Varlık", aranan);
    }

    public bool SembolVarMi(string sembol)
    {
        string aranan = sembol.Trim().ToUpperInvariant();
        return _varliklar.Listele().Any(v => v.Sembol == aranan);
    }

    // ---- Güncelle ----

    public void AdDegistir(string sembol, string yeniAd)
    {
        var varlik = SembolIleGetir(sembol);
        _kayitBirimi.TekSeferdeKaydet(() =>
        {
            varlik.AdDegistir(yeniAd);
            _varliklar.Guncelle(varlik);
        });
    }

    // ---- Sil ----

    /// <summary>Emir veya pozisyonlarda kullanılan varlık silinemez (veritabanı ilişkisi bunu engeller).</summary>
    public void Sil(string sembol)
    {
        var varlik = SembolIleGetir(sembol);
        try
        {
            _kayitBirimi.TekSeferdeKaydet(() => _varliklar.Sil(varlik));
        }
        catch (VeriKaydedilemediException ex)
        {
            throw new IslemReddedildiException($"{varlik.Sembol} emir, işlem veya pozisyonlarda kullanıldığı için silinemez. ({ex.Message})");
        }
    }
}
