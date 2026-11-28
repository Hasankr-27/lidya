using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Fiyat;

/// <summary>
/// Rastgele yürüyüş (random walk) ile sahte fiyat üretir. AdimIlerle() her çağrıldığında
/// tüm fiyatlar en fazla ±oynaklık oranında rastgele değişir. Aynı seed aynı fiyat dizisini verir (test için).
/// </summary>
public class SimuleFiyatSaglayici : IFiyatSaglayici
{
    /// <summary>
    /// ÖRNEK BAŞLANGIÇ DEĞERLERİ: gerçek piyasa fiyatı değildir, sadece simülasyonun makul bir yerden başlaması içindir.
    /// ABD hisseleri USD, BIST hisseleri ve döviz çiftleri TRY cinsindendir.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, decimal> OrnekBaslangicFiyatlari = new Dictionary<string, decimal>
    {
        ["AAPL"] = 230m, ["MSFT"] = 420m, ["NVDA"] = 130m, ["TSLA"] = 250m, ["AMZN"] = 190m,
        ["THYAO"] = 300m, ["GARAN"] = 120m, ["ASELS"] = 60m, ["EREGL"] = 25m, ["BIMAS"] = 500m,
        ["USDTRY"] = 41m, ["EURTRY"] = 48m, ["GBPTRY"] = 55m, ["CHFTRY"] = 51m, ["JPYTRY"] = 0.28m,
    };

    private const decimal EnDusukFiyat = 0.0001m;

    private readonly Dictionary<string, decimal> _fiyatlar;
    private readonly Random _rastgele;
    private readonly decimal _oynaklik;

    /// <param name="seed">Verilirse sonuçlar tekrarlanabilir olur; verilmezse her çalıştırmada farklıdır.</param>
    /// <param name="oynaklik">Adım başına en büyük değişim oranı (0.02 = %2).</param>
    /// <param name="baslangicFiyatlari">Verilmezse OrnekBaslangicFiyatlari kullanılır.</param>
    public SimuleFiyatSaglayici(int? seed = null, decimal oynaklik = 0.02m, IReadOnlyDictionary<string, decimal>? baslangicFiyatlari = null)
    {
        if (oynaklik <= 0 || oynaklik >= 1)
            throw new ArgumentOutOfRangeException(nameof(oynaklik), "Oynaklık 0 ile 1 arasında olmalı.");

        _fiyatlar = new Dictionary<string, decimal>(baslangicFiyatlari ?? OrnekBaslangicFiyatlari, StringComparer.OrdinalIgnoreCase);
        _rastgele = seed.HasValue ? new Random(seed.Value) : new Random();
        _oynaklik = oynaklik;
    }

    public string KaynakAdi => "Simülasyon";

    public Task<decimal> GuncelFiyatAlAsync(Varlik varlik) => Task.FromResult(MevcutFiyat(varlik.Sembol));

    /// <summary>Sembolün şu anki fiyatı; zamanı ilerletmez. Kur servisi de bunu kullanır.</summary>
    public decimal MevcutFiyat(string sembol)
    {
        if (!_fiyatlar.TryGetValue(sembol, out var fiyat))
            throw new FiyatAlinamadiException(sembol, "simüle fiyat tanımlı değil (katalog dışı sembol)");
        return fiyat;
    }

    /// <summary>
    /// Bir sembolün fiyatını verilen değere sabitler; sonraki adımlar bu değerden devam eder.
    /// DovizFiyatSaglayici günlük gerçek kuru başlangıç noktası yapmak için kullanır.
    /// </summary>
    public void FiyatSabitle(string sembol, decimal fiyat)
    {
        if (fiyat <= 0)
            throw new ArgumentOutOfRangeException(nameof(fiyat), "Fiyat sıfırdan büyük olmalı.");
        _fiyatlar[sembol] = fiyat;
    }

    /// <summary>Piyasayı bir adım ilerletir: her sembolün fiyatı rastgele biraz değişir.</summary>
    public void AdimIlerle()
    {
        // Sözlüğü dolaşırken değiştirmemek için anahtarların kopyası üzerinde dönüyoruz.
        foreach (var sembol in _fiyatlar.Keys.ToList())
        {
            // -1 ile +1 arasında rastgele sayı × oynaklık = bu adımdaki değişim oranı.
            decimal degisim = ((decimal)_rastgele.NextDouble() * 2m - 1m) * _oynaklik;
            decimal yeni = Math.Round(_fiyatlar[sembol] * (1m + degisim), 4);
            _fiyatlar[sembol] = Math.Max(yeni, EnDusukFiyat);
        }
    }
}
