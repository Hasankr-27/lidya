namespace PortfolioSim.Data.Depolar;

/// <summary>Her tablo için ortak CRUD sözleşmesi (generic arayüz).</summary>
public interface IVeriDeposu<T> where T : class
{
    T? IdIleGetir(int id);
    IReadOnlyList<T> Listele();
    void Ekle(T kayit);
    void Guncelle(T kayit);
    void Sil(T kayit);

    /// <summary>Bekleyen tüm değişiklikleri veritabanına yazar. Birden çok değişikliği birlikte yazmak için KayitBirimi kullanılır.</summary>
    void Kaydet();
}
