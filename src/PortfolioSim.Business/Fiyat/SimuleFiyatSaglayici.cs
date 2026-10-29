namespace PortfolioSim.Business.Fiyat;

/// <summary>
/// Rastgele yürüyüş (random walk) ile sahte fiyat üretir: her adımda fiyat
/// en fazla ±oynaklık oranında rastgele değişir. Aynı seed aynı fiyat dizisini verir (test için).
/// </summary>
public class SimuleFiyatSaglayici : IFiyatSaglayici
{
    private const decimal EnDusukFiyat = 0.01m;

    private readonly Dictionary<string, decimal> _fiyatlar;
    private readonly Random _rastgele;
    private readonly decimal _oynaklik;

    /// <param name="baslangicFiyatlari">Sembol -> başlangıç fiyatı.</param>
    /// <param name="seed">Verilirse sonuçlar tekrarlanabilir olur; verilmezse her çalıştırmada farklıdır.</param>
    /// <param name="oynaklik">Adım başına en büyük değişim oranı (0.02 = %2).</param>
    public SimuleFiyatSaglayici(IDictionary<string, decimal> baslangicFiyatlari, int? seed = null, decimal oynaklik = 0.02m)
    {
        if (oynaklik <= 0 || oynaklik >= 1)
            throw new ArgumentOutOfRangeException(nameof(oynaklik), "Oynaklık 0 ile 1 arasında olmalı.");

        _fiyatlar = new Dictionary<string, decimal>(baslangicFiyatlari, StringComparer.OrdinalIgnoreCase);
        _rastgele = seed.HasValue ? new Random(seed.Value) : new Random();
        _oynaklik = oynaklik;
    }

    public decimal MevcutFiyat(string sembol)
    {
        if (!_fiyatlar.TryGetValue(sembol, out var fiyat))
            throw new ArgumentException($"'{sembol}' için fiyat tanımlı değil.", nameof(sembol));
        return fiyat;
    }

    public decimal SonrakiFiyat(string sembol)
    {
        decimal mevcut = MevcutFiyat(sembol);

        // -1 ile +1 arasında rastgele bir sayı; oynaklıkla çarpılıp fiyata oran olarak eklenir.
        decimal degisim = ((decimal)_rastgele.NextDouble() * 2m - 1m) * _oynaklik;
        decimal yeni = Math.Round(mevcut * (1m + degisim), 2);

        _fiyatlar[sembol] = Math.Max(yeni, EnDusukFiyat);
        return _fiyatlar[sembol];
    }
}
