using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Business.Motor;

/// <summary>
/// Bir emir verilmeden önceki tahmin (asistanın emir taslağı özetinde gösterilir). Fiyat o ana kadar değişebileceği
/// için değerler yaklaşıktır; asıl tutar emir gerçekleşirken EmirMotoru'nda hesaplanır.
/// Fiyat ya da kur o an alınamadıysa ilgili alanlar null'dır (özet "hesaplanamadı" der).
/// </summary>
/// <param name="GuncelFiyat">Varlığın şu anki fiyatı, kendi para biriminde.</param>
/// <param name="BirimFiyat">Hesapta kullanılan fiyat: limit/stop fiyatı ya da (piyasa emrinde) güncel fiyat.</param>
/// <param name="Tutar">Adet × birim fiyat, hesap para biriminde, komisyonsuz.</param>
public sealed record EmirTahmini(EmirYonu Yon, decimal? GuncelFiyat, decimal? BirimFiyat, ParaBirimi VarlikParaBirimi,
    decimal? Tutar, decimal? Komisyon, ParaBirimi HesapParaBirimi)
{
    /// <summary>Alışta ödenecek (tutar + komisyon), satışta eline geçecek (tutar − komisyon).</summary>
    public decimal? NetTutar => Tutar is not { } t || Komisyon is not { } k ? null : Yon == EmirYonu.Al ? t + k : t - k;
}
