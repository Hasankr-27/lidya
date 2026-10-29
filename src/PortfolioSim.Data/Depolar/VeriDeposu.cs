using PortfolioSim.Data.Baglam;

namespace PortfolioSim.Data.Depolar;

/// <summary>
/// Generic depo: CRUD kodunu bir kez yazıp her tablo için yeniden kullanırız.
/// Güncelleme için ayrı metod yok: EF izlenen nesnedeki değişikliği Kaydet() ile yazar.
/// </summary>
public class VeriDeposu<T> : IVeriDeposu<T> where T : class
{
    protected readonly PortfolioSimContext Baglam;

    public VeriDeposu(PortfolioSimContext baglam)
    {
        Baglam = baglam;
    }

    public T? IdIleGetir(int id) => Baglam.Set<T>().Find(id);

    public IReadOnlyList<T> Listele() => Baglam.Set<T>().ToList();

    public void Ekle(T varlik) => Baglam.Set<T>().Add(varlik);

    public void Sil(T varlik) => Baglam.Set<T>().Remove(varlik);

    public void Kaydet() => Baglam.SaveChanges();
}
