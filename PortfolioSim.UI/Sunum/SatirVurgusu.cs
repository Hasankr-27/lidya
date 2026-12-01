namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Fiyatı değişen satırın kısa süreli renk vurgusu: artışta açık yeşil, düşüşte açık kırmızı başlar ve
/// Sure boyunca yavaşça normal arka plana döner. Sadece görünümdür; hangi sembolün ne zaman değiştiğini tutar.
/// </summary>
public sealed class SatirVurgusu
{
    private static readonly Color ArtisRengi = Color.FromArgb(190, 240, 200);
    private static readonly Color DusesRengi = Color.FromArgb(250, 200, 200);

    private readonly Dictionary<string, (DateTime Baslangic, bool Artis)> _vurgular = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Vurgunun tamamen sönmesi için geçen süre.</summary>
    public TimeSpan Sure { get; } = TimeSpan.FromSeconds(1);

    /// <summary>Sönmemiş vurgu var mı? (Varsa ekranın kısa aralıklarla yeniden çizilmesi gerekir.)</summary>
    public bool AktifVarMi
    {
        get
        {
            Temizle();
            return _vurgular.Count > 0;
        }
    }

    /// <summary>Sembolün fiyatı değişti: vurguyu baştan başlat.</summary>
    public void Isaretle(string sembol, bool artis) => _vurgular[sembol] = (DateTime.Now, artis);

    /// <summary>
    /// Satırın şu anki arka plan rengi: vurgu rengiyle normal renk arasında, geçen süreye göre karışım.
    /// Vurgu yoksa veya söndüyse null (normal görünüm).
    /// </summary>
    public Color? Renk(string? sembol, Color normal)
    {
        if (sembol is null || !_vurgular.TryGetValue(sembol, out var v))
            return null;

        double gecen = (DateTime.Now - v.Baslangic).TotalMilliseconds / Sure.TotalMilliseconds;
        if (gecen >= 1)
            return null;

        var baslangic = v.Artis ? ArtisRengi : DusesRengi;
        return Karistir(baslangic, normal, gecen);
    }

    private void Temizle()
    {
        foreach (var sembol in _vurgular.Where(k => DateTime.Now - k.Value.Baslangic >= Sure).Select(k => k.Key).ToList())
            _vurgular.Remove(sembol);
    }

    /// <summary>oran = 0 → a, oran = 1 → b.</summary>
    private static Color Karistir(Color a, Color b, double oran) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * oran),
        (int)(a.G + (b.G - a.G) * oran),
        (int)(a.B + (b.B - a.B) * oran));
}
