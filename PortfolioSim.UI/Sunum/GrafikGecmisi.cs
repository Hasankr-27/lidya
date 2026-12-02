namespace PortfolioSim.UI.Sunum;

/// <summary>Grafikte tek bir nokta: zaman (yerel saat), o andaki değer ve değerin geldiği kaynak (varsa).</summary>
public readonly record struct GrafikNoktasi(DateTime Zaman, decimal Deger, string? Kaynak = null);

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
/// Grafik verisi. Bir varlığın fiyatı üç seriden gelir:
///   - Canlı seri: her ekran tazelemesindeki fiyat (son <see cref="NoktaSayisi"/> nokta), sadece bellekte.
///   - Kalıcı (dakikalık) seri: veritabanındaki dakikalık kayıtlar (son <see cref="KaliciSure"/>).
///   - Günlük seri: geçmiş doldurmadan gelen gün sonu fiyatları (TCMB, Finnhub, simüle geçmiş).
/// "24 saat" görünümü: kalıcı serinin canlı seriden ÖNCEKİ kısmı + canlı seri (geçmiş uzun, son dakikalar ayrıntılı).
/// "30 gün" görünümü: günlük seri + en son fiyat (bugün).
/// Portföy toplam değeri yalnızca canlı tutulur. Yalnızca UI thread'inden kullanılır. Zamanlar yerel saattir.
/// </summary>
public sealed class GrafikGecmisi
{
    private readonly Dictionary<string, KayanPencere<GrafikNoktasi>> _fiyatlar = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<GrafikNoktasi>> _kalici = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SortedList<DateTime, GrafikNoktasi>> _gunluk = new(StringComparer.OrdinalIgnoreCase);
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
    public void FiyatEkle(string sembol, DateTime zaman, decimal fiyat, string? kaynak = null)
    {
        if (!_fiyatlar.TryGetValue(sembol, out var pencere))
            _fiyatlar[sembol] = pencere = new KayanPencere<GrafikNoktasi>(NoktaSayisi);
        pencere.Ekle(new GrafikNoktasi(zaman, fiyat, kaynak));
    }

    /// <summary>Kalıcı seriye nokta ekler (açılışta veritabanından, sonra her yeni dakikalık kayıtta). Sıralı gelmelidir.</summary>
    public void KaliciEkle(string sembol, DateTime zaman, decimal fiyat, string? kaynak = null)
    {
        if (!_kalici.TryGetValue(sembol, out var liste))
            _kalici[sembol] = liste = new List<GrafikNoktasi>();
        liste.Add(new GrafikNoktasi(zaman, fiyat, kaynak));

        // Süresi dolan baştaki noktalar düşer (liste zamana göre sıralı).
        var sinir = zaman - KaliciSure;
        int eskiSayisi = liste.FindIndex(n => n.Zaman >= sinir);
        if (eskiSayisi > 0)
            liste.RemoveRange(0, eskiSayisi);
    }

    /// <summary>
    /// Günlük seriye nokta ekler. Geçmiş doldurma arka planda bittiğinde eski günler sonradan gelir;
    /// liste zamana göre sıralı tutulur, aynı gün ikinci kez gelirse üzerine yazılır.
    /// </summary>
    public void GunlukEkle(string sembol, DateTime zaman, decimal fiyat, string kaynak)
    {
        if (!_gunluk.TryGetValue(sembol, out var liste))
            _gunluk[sembol] = liste = new SortedList<DateTime, GrafikNoktasi>();
        liste[zaman] = new GrafikNoktasi(zaman, fiyat, kaynak);
    }

    public void PortfoyEkle(DateTime zaman, decimal toplamDeger) => _portfoy.Ekle(new GrafikNoktasi(zaman, toplamDeger));

    /// <summary>Yeni simülasyona geçince portföy serisi sıfırlanır (fiyat geçmişi hesaptan bağımsızdır, kalır).</summary>
    public void PortfoyuTemizle() => _portfoy.Temizle();

    /// <summary>"24 saat" görünümü: kalıcı serinin canlı seriden önceki kısmı + canlı seri, eskiden yeniye.</summary>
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

    /// <summary>"30 gün" görünümünde gösterilen iş günü sayısı.</summary>
    public const int GrafikGunSayisi = 30;

    /// <summary>"30 gün" görünümü: günlük seri + en son bilinen fiyat (bugünün noktası), eskiden yeniye.</summary>
    public IReadOnlyList<GrafikNoktasi> GunlukFiyatlar(string sembol)
    {
        // Veritabanında 60 iş günü tutulur (görünüm kartının 50 günlük ortalaması için); grafik son 30 iş gününü gösterir.
        var liste = _gunluk.TryGetValue(sembol, out var gunluk) ? gunluk.Values.TakeLast(GrafikGunSayisi).ToList() : new List<GrafikNoktasi>();
        var son = Fiyatlar(sembol).LastOrDefault();
        if (son.Zaman != default && (liste.Count == 0 || son.Zaman > liste[^1].Zaman))
            liste.Add(son);
        return liste;
    }

    /// <summary>
    /// "Alımdan beri" görünümü: <paramref name="baslangic"/>'tan bugüne. Ayrıntılı (dakikalık + canlı) verinin başladığı
    /// ana kadar günlük kapanışlar, sonrası ayrıntılı veri; eskiden yeniye.
    /// </summary>
    public IReadOnlyList<GrafikNoktasi> AraliktakiFiyatlar(string sembol, DateTime baslangic)
    {
        var ayrintili = Fiyatlar(sembol).Where(n => n.Zaman >= baslangic).ToList();
        var ayrintiliBasi = ayrintili.Count > 0 ? ayrintili[0].Zaman : DateTime.MaxValue;

        var gunluk = _gunluk.TryGetValue(sembol, out var liste)
            ? liste.Values.Where(n => n.Zaman >= baslangic.Date && n.Zaman < ayrintiliBasi)
            : [];
        return gunluk.Concat(ayrintili).ToList();
    }

    /// <summary>Bugünden önceki son günlük kapanış (günlük değişimi hesaplamak için); bilinmiyorsa null.</summary>
    public decimal? OncekiKapanis(string sembol, DateTime bugun)
    {
        if (!_gunluk.TryGetValue(sembol, out var liste))
            return null;
        for (int i = liste.Count - 1; i >= 0; i--)
        {
            if (liste.Keys[i].Date < bugun.Date)
                return liste.Values[i].Deger;
        }
        return null;
    }

    public IReadOnlyList<GrafikNoktasi> Portfoy() => _portfoy.Listele();
}
