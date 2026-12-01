namespace PortfolioSim.UI.Sunum;

/// <summary>Grafikte tek bir nokta: zaman ve o andaki değer.</summary>
public readonly record struct GrafikNoktasi(DateTime Zaman, decimal Deger);

/// <summary>
/// En fazla Kapasite kadar öğe tutan liste (generic). Yeni öğe eklenince doluysa en eski öğe düşer.
/// Grafikte "son N nokta" göstermek için kullanılır.
/// </summary>
public sealed class KayanPencere<T>
{
    private readonly Queue<T> _ogeler = new();

    public int Kapasite { get; }

    public KayanPencere(int kapasite)
    {
        if (kapasite <= 0)
            throw new ArgumentOutOfRangeException(nameof(kapasite), "Kapasite sıfırdan büyük olmalı.");
        Kapasite = kapasite;
    }

    public int Sayi => _ogeler.Count;

    public void Ekle(T oge)
    {
        _ogeler.Enqueue(oge);
        while (_ogeler.Count > Kapasite)
            _ogeler.Dequeue();   // en eski nokta düşer
    }

    public void Temizle() => _ogeler.Clear();

    /// <summary>Eskiden yeniye sıralı kopya.</summary>
    public IReadOnlyList<T> Listele() => _ogeler.ToList();
}

/// <summary>
/// Grafik verisi. Bir varlığın fiyat grafiği iki kaynaktan birleşir:
///   - Kalıcı seri: veritabanındaki fiyat geçmişi (dakikada bir kayıt, son <see cref="KaliciSure"/>).
///     Açılışta yüklenir, uygulama açıkken yeni dakikalık kayıtlar eklenir.
///   - Canlı seri: her ekran tazelemesindeki fiyat (son <see cref="NoktaSayisi"/> nokta), sadece bellekte.
/// Çizimde kalıcı serinin canlı seriden ÖNCEKİ kısmı + canlı seri gösterilir: geçmiş uzun, son dakikalar ayrıntılı.
/// Portföy toplam değeri yalnızca canlı tutulur. Yalnızca UI thread'inden kullanılır. Zamanlar yerel saattir.
/// </summary>
public sealed class GrafikGecmisi
{
    private readonly Dictionary<string, KayanPencere<GrafikNoktasi>> _fiyatlar = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<GrafikNoktasi>> _kalici = new(StringComparer.OrdinalIgnoreCase);
    private readonly KayanPencere<GrafikNoktasi> _portfoy;

    public int NoktaSayisi { get; }

    /// <summary>Kalıcı seride tutulan süre; daha eski noktalar düşer.</summary>
    public TimeSpan KaliciSure { get; }

    /// <param name="noktaSayisi">Canlı seride tutulacak en fazla nokta (örn. 100).</param>
    /// <param name="kaliciSure">Kalıcı seride tutulacak süre (varsayılan 24 saat).</param>
    public GrafikGecmisi(int noktaSayisi = 100, TimeSpan? kaliciSure = null)
    {
        NoktaSayisi = noktaSayisi;
        KaliciSure = kaliciSure ?? TimeSpan.FromHours(24);
        _portfoy = new KayanPencere<GrafikNoktasi>(noktaSayisi);
    }

    /// <summary>Canlı seriye nokta ekler (her ekran tazelemesinde).</summary>
    public void FiyatEkle(string sembol, DateTime zaman, decimal fiyat)
    {
        if (!_fiyatlar.TryGetValue(sembol, out var pencere))
            _fiyatlar[sembol] = pencere = new KayanPencere<GrafikNoktasi>(NoktaSayisi);
        pencere.Ekle(new GrafikNoktasi(zaman, fiyat));
    }

    /// <summary>Kalıcı seriye nokta ekler (açılışta veritabanından, sonra her yeni dakikalık kayıtta). Sıralı gelmelidir.</summary>
    public void KaliciEkle(string sembol, DateTime zaman, decimal fiyat)
    {
        if (!_kalici.TryGetValue(sembol, out var liste))
            _kalici[sembol] = liste = new List<GrafikNoktasi>();
        liste.Add(new GrafikNoktasi(zaman, fiyat));

        // Süresi dolan baştaki noktalar düşer (liste zamana göre sıralı).
        var sinir = zaman - KaliciSure;
        int eskiSayisi = liste.FindIndex(n => n.Zaman >= sinir);
        if (eskiSayisi > 0)
            liste.RemoveRange(0, eskiSayisi);
    }

    public void PortfoyEkle(DateTime zaman, decimal toplamDeger) => _portfoy.Ekle(new GrafikNoktasi(zaman, toplamDeger));

    /// <summary>Yeni simülasyona geçince portföy serisi sıfırlanır (fiyat geçmişi hesaptan bağımsızdır, kalır).</summary>
    public void PortfoyuTemizle() => _portfoy.Temizle();

    /// <summary>Çizilecek noktalar: kalıcı serinin canlı seriden önceki kısmı + canlı seri, eskiden yeniye.</summary>
    public IReadOnlyList<GrafikNoktasi> Fiyatlar(string sembol)
    {
        var canli = _fiyatlar.TryGetValue(sembol, out var pencere) ? pencere.Listele() : Array.Empty<GrafikNoktasi>();
        if (!_kalici.TryGetValue(sembol, out var kalici) || kalici.Count == 0)
            return canli;
        if (canli.Count == 0)
            return kalici.ToList();

        var ilkCanli = canli[0].Zaman;
        return kalici.TakeWhile(n => n.Zaman < ilkCanli).Concat(canli).ToList();
    }

    public IReadOnlyList<GrafikNoktasi> Portfoy() => _portfoy.Listele();
}
