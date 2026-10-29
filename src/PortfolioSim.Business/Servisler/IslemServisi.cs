using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Servisler;

/// <summary>
/// İşlem geçmişi. İşlemler elle oluşturulmaz: emir gerçekleşince EmirServisi tarafından yazılır.
/// İşlem kayıtları bilerek GÜNCELLENEMEZ: geçmiş bir alım-satımın fiyatını veya tutarını değiştirmek
/// muhasebe kaydını bozar (denetim izi). Okuma ve geçmişi temizlemek için silme vardır.
/// </summary>
public class IslemServisi
{
    private readonly IslemDeposu _islemler;
    private readonly KayitBirimi _kayitBirimi;

    public IslemServisi(IslemDeposu islemler, KayitBirimi kayitBirimi)
    {
        _islemler = islemler;
        _kayitBirimi = kayitBirimi;
    }

    public IReadOnlyList<Islem> HesabinIslemleri(int hesapId) => _islemler.HesabinIslemleri(hesapId);

    public Islem Getir(int islemId) =>
        _islemler.IdIleGetir(islemId) ?? throw new KayitBulunamadiException("İşlem", islemId);

    /// <summary>Bir işlem kaydını geçmişten siler. Bakiye ve pozisyon değişmez; sadece kayıt kalkar.</summary>
    public void Sil(int islemId)
    {
        var islem = Getir(islemId);
        _kayitBirimi.TekSeferdeKaydet(() => _islemler.Sil(islem));
    }
}
