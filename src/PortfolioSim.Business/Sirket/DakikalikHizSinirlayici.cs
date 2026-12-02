namespace PortfolioSim.Business.Sirket;

/// <summary>
/// Kayan pencere hız sınırlayıcı: son 60 saniyede en fazla N istek. Sunucu 429 derse belirtilen süre boyunca
/// hiç istek attırmaz. Zaman dışarıdan verilir (testte "1 dakika sonra" kolayca denenir).
/// </summary>
public sealed class DakikalikHizSinirlayici
{
    private static readonly TimeSpan Pencere = TimeSpan.FromMinutes(1);

    private readonly int _enFazla;
    private readonly Queue<DateTime> _istekler = new();
    private DateTime? _beklemeBitisi;

    public DakikalikHizSinirlayici(int dakikadaEnFazlaIstek)
    {
        if (dakikadaEnFazlaIstek <= 0)
            throw new ArgumentOutOfRangeException(nameof(dakikadaEnFazlaIstek), "Hız sınırı sıfırdan büyük olmalı.");
        _enFazla = dakikadaEnFazlaIstek;
    }

    /// <summary>Şimdi istek atılabilir mi? Atılabiliyorsa isteği sayar (true); atılamıyorsa ne kadar beklenmesi gerektiğini verir.</summary>
    public bool IzinAl(DateTime simdi, out TimeSpan bekleme)
    {
        if (_beklemeBitisi is { } bitis && simdi < bitis)
        {
            bekleme = bitis - simdi;
            return false;
        }

        while (_istekler.Count > 0 && simdi - _istekler.Peek() >= Pencere)
            _istekler.Dequeue();

        if (_istekler.Count >= _enFazla)
        {
            bekleme = Pencere - (simdi - _istekler.Peek());
            return false;
        }

        _istekler.Enqueue(simdi);
        bekleme = TimeSpan.Zero;
        return true;
    }

    /// <summary>Sunucu "çok fazla istek" (HTTP 429) dedi: bu süre boyunca istek atılmaz.</summary>
    public void SunucuDurdurdu(DateTime simdi, TimeSpan sure) => _beklemeBitisi = simdi + sure;
}
