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
/// Grafik verisi: her sembolün fiyat geçmişi ve portföy toplam değerinin geçmişi.
/// Sadece BELLEKTE tutulur (veritabanına yazılmaz); uygulama kapanınca silinir.
/// Yalnızca UI thread'inden kullanılır.
/// </summary>
public sealed class GrafikGecmisi
{
    private readonly Dictionary<string, KayanPencere<GrafikNoktasi>> _fiyatlar = new(StringComparer.OrdinalIgnoreCase);
    private readonly KayanPencere<GrafikNoktasi> _portfoy;

    public int NoktaSayisi { get; }

    /// <param name="noktaSayisi">Her seride tutulacak en fazla nokta (örn. 100).</param>
    public GrafikGecmisi(int noktaSayisi = 100)
    {
        NoktaSayisi = noktaSayisi;
        _portfoy = new KayanPencere<GrafikNoktasi>(noktaSayisi);
    }

    public void FiyatEkle(string sembol, DateTime zaman, decimal fiyat)
    {
        if (!_fiyatlar.TryGetValue(sembol, out var pencere))
            _fiyatlar[sembol] = pencere = new KayanPencere<GrafikNoktasi>(NoktaSayisi);
        pencere.Ekle(new GrafikNoktasi(zaman, fiyat));
    }

    public void PortfoyEkle(DateTime zaman, decimal toplamDeger) => _portfoy.Ekle(new GrafikNoktasi(zaman, toplamDeger));

    /// <summary>Yeni simülasyona geçince portföy serisi sıfırlanır (fiyat geçmişi hesaptan bağımsızdır, kalır).</summary>
    public void PortfoyuTemizle() => _portfoy.Temizle();

    public IReadOnlyList<GrafikNoktasi> Fiyatlar(string sembol) =>
        _fiyatlar.TryGetValue(sembol, out var pencere) ? pencere.Listele() : Array.Empty<GrafikNoktasi>();

    public IReadOnlyList<GrafikNoktasi> Portfoy() => _portfoy.Listele();
}
