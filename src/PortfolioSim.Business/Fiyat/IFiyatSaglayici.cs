namespace PortfolioSim.Business.Fiyat;

/// <summary>
/// Fiyat kaynağının sözleşmesi. Bugün simüle fiyat üretiyoruz; yarın gerçek bir API
/// aynı arayüzü uygularsa EmirMotoru'nda tek satır değişmez (arayüz sayesinde esneklik).
/// </summary>
public interface IFiyatSaglayici
{
    /// <summary>Sembolün şu anki fiyatını, zamanı ilerletmeden verir.</summary>
    decimal MevcutFiyat(string sembol);

    /// <summary>Piyasayı bir adım ilerletir ve sembolün yeni fiyatını verir.</summary>
    decimal SonrakiFiyat(string sembol);
}
