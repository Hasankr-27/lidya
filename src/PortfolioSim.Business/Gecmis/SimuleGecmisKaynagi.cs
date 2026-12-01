using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Gecmis;

/// <summary>
/// BIST hisseleri için gerçek bir geçmiş kaynağı bağlı değil: güncel fiyattan GERİYE doğru rastgele yürüyüşle
/// (günde en fazla ±<see cref="GunlukOynaklik"/>) uydurma bir geçmiş üretilir. Gerçek veri olmadığı açıkça görünsün
/// diye kayıtlar "Simüle geçmiş" kaynağıyla işaretlenir; grafikte de bu yazar.
///
/// Rastgelelik sembolden türetilen sabit bir tohumla yapılır: aynı sembol her açılışta aynı geçmişi üretir.
/// Ağa çıkmaz, hata vermez.
/// </summary>
public class SimuleGecmisKaynagi : IGecmisFiyatKaynagi
{
    private readonly IReadOnlyDictionary<string, decimal> _guncelFiyatlar;

    /// <summary>Bir günden diğerine en fazla oransal değişim (0,015 = %1,5).</summary>
    public decimal GunlukOynaklik { get; }

    public string Ad => FiyatKaynaklari.SimuleGecmis;

    /// <param name="guncelFiyatlar">Sembol → şu anki fiyat; geçmiş bu fiyattan geriye doğru üretilir.</param>
    public SimuleGecmisKaynagi(IReadOnlyDictionary<string, decimal> guncelFiyatlar, decimal gunlukOynaklik = 0.015m)
    {
        if (gunlukOynaklik is <= 0 or >= 1)
            throw new ArgumentOutOfRangeException(nameof(gunlukOynaklik), "Oynaklık 0 ile 1 arasında olmalı.");
        _guncelFiyatlar = guncelFiyatlar;
        GunlukOynaklik = gunlukOynaklik;
    }

    public bool Destekler(Varlik varlik) => varlik.Piyasa == Piyasa.BIST;

    public Task<IReadOnlyList<FiyatKaydi>> GetirAsync(IReadOnlyList<EksikGunler> istekler, ICollection<string> gunluk,
        CancellationToken iptal = default)
    {
        var kayitlar = new List<FiyatKaydi>();
        foreach (var (varlik, gunler) in istekler)
        {
            if (!_guncelFiyatlar.TryGetValue(varlik.Sembol, out var fiyat) || fiyat <= 0)
            {
                gunluk.Add($"Simüle geçmiş {varlik.Sembol}: güncel fiyat yok, atlandı.");
                continue;
            }

            var rastgele = new Random(Tohum(varlik.Sembol));
            // Yeniden eskiye: her gün bir önceki (daha yeni) günün fiyatından küçük bir oranla sapar.
            foreach (var gun in gunler.OrderByDescending(g => g))
            {
                decimal degisim = ((decimal)rastgele.NextDouble() * 2 - 1) * GunlukOynaklik;
                fiyat = Math.Round(fiyat / (1 + degisim), 2);
                kayitlar.Add(new FiyatKaydi(varlik, fiyat, FiyatKaynaklari.GunlukZaman(gun), FiyatKaydiTuru.Gunluk, Ad));
            }
        }
        return Task.FromResult<IReadOnlyList<FiyatKaydi>>(kayitlar);
    }

    /// <summary>
    /// Sembolden sabit bir sayı. string.GetHashCode her çalıştırmada değişebildiği için kullanılmaz;
    /// basit bir çarpım-toplam ile her zaman aynı sonuç alınır.
    /// </summary>
    private static int Tohum(string sembol)
    {
        int tohum = 17;
        foreach (char c in sembol.ToUpperInvariant())
            tohum = unchecked(tohum * 31 + c);
        return tohum;
    }
}
