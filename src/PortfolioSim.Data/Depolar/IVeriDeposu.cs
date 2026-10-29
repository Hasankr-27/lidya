namespace PortfolioSim.Data.Depolar;

/// <summary>Her varlık sınıfı için ortak CRUD sözleşmesi (generic arayüz).</summary>
public interface IVeriDeposu<T> where T : class
{
    T? IdIleGetir(int id);
    IReadOnlyList<T> Listele();
    void Ekle(T varlik);
    void Sil(T varlik);

    /// <summary>Bekleyen tüm değişiklikleri (ekleme, güncelleme, silme) veritabanına yazar.</summary>
    void Kaydet();
}
