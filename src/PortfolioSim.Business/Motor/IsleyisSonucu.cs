using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Motor;

/// <summary>Bir emrin bu turda ne olduğunu anlatır.</summary>
public enum IsleyisDurumu
{
    /// <summary>Koşul sağlanmadı, emir beklemeye devam ediyor.</summary>
    Bekliyor,

    /// <summary>Emir gerçekleşti, Islem kaydı oluştu.</summary>
    Gerceklesti,

    /// <summary>Kalıcı bir nedenle (bakiye/pozisyon yetersiz, geçersiz emir) iptal edildi.</summary>
    IptalEdildi,

    /// <summary>Geçici bir nedenle (fiyat veya kur alınamadı) bu tur işlenemedi; emir beklemede kalır.</summary>
    Islenemedi
}

/// <summary>Emir motorunun her emir için döndürdüğü sonuç: hangi emir, ne oldu, hata varsa mesajı.</summary>
public record IsleyisSonucu(Emir Emir, IsleyisDurumu Durum, Islem? Islem = null, string? HataMesaji = null);
