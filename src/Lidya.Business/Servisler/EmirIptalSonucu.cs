namespace Lidya.Business.Servisler;

/// <summary>Tek bir emrin kullanıcı iptali sonucu (bkz. EmirServisi.KullaniciIptaliYap).</summary>
/// <param name="EmirId">İptal istenen emrin numarası.</param>
/// <param name="Sembol">Emrin varlığı; emir açık simülasyonda bulunamadıysa null.</param>
/// <param name="IptalEdildi">Emir şimdi iptal edildiyse true.</param>
/// <param name="Neden">İptal edilemediyse kullanıcıya gösterilecek neden; edildiyse null.</param>
public sealed record EmirIptalSonucu(int EmirId, string? Sembol, bool IptalEdildi, string? Neden);
