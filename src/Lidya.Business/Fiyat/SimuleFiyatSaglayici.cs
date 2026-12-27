using Lidya.Business.Gunluk;
using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;

namespace Lidya.Business.Fiyat;

/// <summary>
/// Sahte fiyat üretir. AdimIlerle() her çağrıldığında piyasa bir tur (varsayılan gerçek zaman: 3 sn = 0,05 dakika) ilerler ve her fiyat:
///   1. normal dağılımlı rastgele bir oranda değişir (sapma piyasanın günlük oynaklığından türetilir),
///   2. referans fiyatına doğru biraz geri çekilir,
///   3. referansın ±bant aralığı dışına çıktıysa bant sınırına sabitlenir ve olay günlüğe yazılır.
/// Referans; gerçek kaynaktan gelen fiyattır (FiyatSabitle ile verilir), yoksa başlangıç fiyatıdır.
/// Ayarların hepsi OynaklikAyarlari'nda. Aynı seed aynı fiyat dizisini verir (test için).
/// </summary>
public class SimuleFiyatSaglayici : IFiyatSaglayici
{
    /// <summary>
    /// ÖRNEK BAŞLANGIÇ DEĞERLERİ: gerçek piyasa fiyatı değildir, sadece simülasyonun makul bir yerden başlaması içindir.
    /// ABD hisseleri USD, BIST hisseleri ve döviz çiftleri TRY cinsindendir.
    /// BIST hisselerinin asıl başlangıç fiyatları baslangic-fiyatlari.json dosyasından okunur
    /// (bkz. BaslangicFiyatlariDosyasi); buradaki BIST değerleri yalnızca dosya yok ya da bozuksa kullanılan yedektir.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, decimal> OrnekBaslangicFiyatlari = new Dictionary<string, decimal>
    {
        ["AAPL"] = 230m, ["MSFT"] = 420m, ["NVDA"] = 130m, ["TSLA"] = 250m, ["AMZN"] = 190m,
        ["THYAO"] = 300m, ["GARAN"] = 120m, ["ASELS"] = 60m, ["EREGL"] = 25m, ["BIMAS"] = 500m,
        ["USDTRY"] = 41m, ["EURTRY"] = 48m, ["GBPTRY"] = 55m, ["CHFTRY"] = 51m, ["JPYTRY"] = 0.28m,
    };

    private const decimal EnDusukFiyat = 0.0001m;
    private const string GunlukKaynagi = "Simülasyon";

    // Katalogdaki her sembolün piyasası (oynaklık ve bant piyasaya göre seçilir).
    private static readonly IReadOnlyDictionary<string, Piyasa> KatalogPiyasalari =
        VarlikKatalogu.Olustur().ToDictionary(v => v.Sembol, v => v.Piyasa, StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, decimal> _fiyatlar;
    private readonly Dictionary<string, decimal> _referanslar;
    private readonly HashSet<string> _bantta = new(StringComparer.OrdinalIgnoreCase);   // son turda bant sınırında olanlar
    private readonly List<string> _bantOlaylari = new();
    private readonly Random _rastgele;
    private readonly IUygulamaGunlugu? _gunluk;

    /// <param name="seed">Verilirse sonuçlar tekrarlanabilir olur; verilmezse her çalıştırmada farklıdır.</param>
    /// <param name="ayarlar">Oynaklık, tur süresi, geri çekme ve bant ayarları; verilmezse OynaklikAyarlari.Varsayilan.</param>
    /// <param name="baslangicFiyatlari">Verilmezse OrnekBaslangicFiyatlari kullanılır. Başlangıç fiyatı ilk referanstır.</param>
    /// <param name="gunluk">Verilirse bant sınırına sabitleme olayları kalıcı günlüğe de yazılır.</param>
    public SimuleFiyatSaglayici(int? seed = null, OynaklikAyarlari? ayarlar = null,
        IReadOnlyDictionary<string, decimal>? baslangicFiyatlari = null, IUygulamaGunlugu? gunluk = null)
    {
        Ayarlar = ayarlar ?? OynaklikAyarlari.Varsayilan;
        Ayarlar.Dogrula();

        _fiyatlar = new Dictionary<string, decimal>(baslangicFiyatlari ?? OrnekBaslangicFiyatlari, StringComparer.OrdinalIgnoreCase);
        _referanslar = new Dictionary<string, decimal>(_fiyatlar, StringComparer.OrdinalIgnoreCase);
        _rastgele = seed.HasValue ? new Random(seed.Value) : new Random();
        _gunluk = gunluk;
    }

    public string KaynakAdi => "Simülasyon";

    /// <summary>Kullanılan oynaklık ayarları (salt okunur).</summary>
    public OynaklikAyarlari Ayarlar { get; }

    /// <summary>Fiyatın bant sınırına sabitlendiği olaylar (ekranda veya testte gösterilebilir).</summary>
    public IReadOnlyList<string> BantOlaylari => _bantOlaylari;

    public Task<decimal> GuncelFiyatAlAsync(Varlik varlik) => Task.FromResult(MevcutFiyat(varlik.Sembol));

    /// <summary>Sembolün şu anki fiyatı; zamanı ilerletmez. Kur servisi de bunu kullanır.</summary>
    public decimal MevcutFiyat(string sembol)
    {
        if (!_fiyatlar.TryGetValue(sembol, out var fiyat))
            throw new FiyatAlinamadiException(sembol, "simüle fiyat tanımlı değil (katalog dışı sembol)");
        return fiyat;
    }

    /// <summary>Sembolün referans fiyatı (gerçek kaynaktan gelen son değer ya da başlangıç fiyatı).</summary>
    public decimal ReferansFiyat(string sembol)
    {
        if (!_referanslar.TryGetValue(sembol, out var referans))
            throw new FiyatAlinamadiException(sembol, "simüle fiyat tanımlı değil (katalog dışı sembol)");
        return referans;
    }

    /// <summary>
    /// Bir sembolün fiyatını verilen değere sabitler ve bu değeri yeni REFERANS yapar; sonraki adımlar bu değerin
    /// etrafında dalgalanır. ReferansliFiyatSaglayiciTemel gerçek fiyat (TCMB kuru, Finnhub fiyatı) geldikçe çağırır.
    /// </summary>
    public void FiyatSabitle(string sembol, decimal fiyat)
    {
        if (fiyat <= 0)
            throw new ArgumentOutOfRangeException(nameof(fiyat), "Fiyat sıfırdan büyük olmalı.");
        _fiyatlar[sembol] = fiyat;
        _referanslar[sembol] = fiyat;
        _bantta.Remove(sembol);
    }

    /// <summary>
    /// Yalnızca referansı değiştirir, fiyatı değil: fiyat sonraki turlarda yeni referansa yavaşça yaklaşır.
    /// (FiyatSabitle ise fiyatı da hemen referansa taşır.) Referans bandı da yeni referansa göre hesaplanır.
    /// </summary>
    public void ReferansBelirle(string sembol, decimal referans)
    {
        if (referans <= 0)
            throw new ArgumentOutOfRangeException(nameof(referans), "Referans sıfırdan büyük olmalı.");
        if (!_fiyatlar.ContainsKey(sembol))
            throw new FiyatAlinamadiException(sembol, "simüle fiyat tanımlı değil (katalog dışı sembol)");
        _referanslar[sembol] = referans;
    }

    /// <summary>Sembolün oynaklık ve bant için kullanılan piyasası; katalog dışı semboller ABD hissesi sayılır.</summary>
    public static Piyasa PiyasasiniBul(string sembol) =>
        KatalogPiyasalari.TryGetValue(sembol, out var piyasa) ? piyasa : Piyasa.ABD;

    /// <summary>Piyasayı bir tur (Ayarlar.TurDakikasi kadar piyasa zamanı) ilerletir.</summary>
    public void AdimIlerle()
    {
        decimal geriCekme = Ayarlar.TurGeriCekmeOrani;

        // Sözlüğü dolaşırken değiştirmemek için anahtarların kopyası üzerinde dönüyoruz.
        foreach (var sembol in _fiyatlar.Keys.ToList())
        {
            var piyasa = PiyasasiniBul(sembol);
            decimal referans = _referanslar[sembol];
            decimal fiyat = _fiyatlar[sembol];

            // 1) Rastgele hareket: standart normal sayı × bu turun sapması.
            decimal degisim = StandartNormal() * Ayarlar.TurSapmasi(piyasa);
            fiyat *= 1m + degisim;

            // 2) Referansa geri çekme: aradaki farkın küçük bir kısmı kapanır.
            fiyat += (referans - fiyat) * geriCekme;
            fiyat = Math.Max(Math.Round(fiyat, 4), EnDusukFiyat);

            // 3) Bant: referansın ±bant oranı dışına çıkamaz (yuvarlamadan sonra bakılır, sınır kesin korunur).
            decimal bant = Ayarlar.Bantlar[piyasa];
            decimal alt = referans * (1m - bant), ust = referans * (1m + bant);
            if (fiyat < alt || fiyat > ust)
            {
                fiyat = fiyat < alt ? alt : ust;
                BantOlayiYaz(sembol, fiyat, referans, bant, ustSinir: fiyat == ust);
            }
            else
            {
                _bantta.Remove(sembol);
            }

            _fiyatlar[sembol] = fiyat;
        }
    }

    /// <summary>Sınıra yeni dayanıldıysa olayı yazar; sınırda kalmaya devam ettiği her turda tekrar yazmaz.</summary>
    private void BantOlayiYaz(string sembol, decimal fiyat, decimal referans, decimal bant, bool ustSinir)
    {
        if (!_bantta.Add(sembol))
            return;

        string mesaj = $"{sembol}: simüle fiyat referansın {(ustSinir ? "üst" : "alt")} bant sınırına sabitlendi " +
                       $"({fiyat:0.####}; referans {referans:0.####}, bant ±%{bant * 100m:0.#})";
        _bantOlaylari.Add($"{DateTime.Now:HH:mm:ss} {mesaj}");   // görüntüleme için yerel saat
        _gunluk?.Yaz(GunlukKaynagi, mesaj);
    }

    /// <summary>
    /// Ortalaması 0, standart sapması 1 olan normal dağılımlı sayı (Box-Muller dönüşümü).
    /// Düzgün dağılımdan farklı olarak küçük hareketler sık, büyük hareketler nadir olur; gerçek fiyatlara daha yakın.
    /// </summary>
    private decimal StandartNormal()
    {
        double u1 = 1.0 - _rastgele.NextDouble();   // (0, 1]: log(0) olmasın
        double u2 = _rastgele.NextDouble();
        return (decimal)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
    }
}
