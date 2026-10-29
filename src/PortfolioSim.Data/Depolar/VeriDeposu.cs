using Microsoft.EntityFrameworkCore;
using PortfolioSim.Data.Baglam;

namespace PortfolioSim.Data.Depolar;

/// <summary>Generic depo: CRUD kodunu bir kez yazıp her tablo için yeniden kullanırız.</summary>
public class VeriDeposu<T> : IVeriDeposu<T> where T : class
{
    protected readonly PortfolioSimContext Baglam;

    public VeriDeposu(PortfolioSimContext baglam)
    {
        Baglam = baglam;
    }

    public T? IdIleGetir(int id) => Baglam.Set<T>().Find(id);

    public IReadOnlyList<T> Listele() => Baglam.Set<T>().ToList();

    public void Ekle(T kayit) => Baglam.Set<T>().Add(kayit);

    /// <summary>
    /// Veritabanından okunan (EF'nin izlediği) nesnedeki değişiklikleri EF zaten görür; sadece
    /// izlenmeyen bir nesne verilirse onu "değişti" olarak işaretleriz.
    /// </summary>
    public void Guncelle(T kayit)
    {
        if (Baglam.Entry(kayit).State == EntityState.Detached)
            Baglam.Set<T>().Update(kayit);
    }

    public void Sil(T kayit) => Baglam.Set<T>().Remove(kayit);

    public void Kaydet() => Baglam.SaveChanges();
}
