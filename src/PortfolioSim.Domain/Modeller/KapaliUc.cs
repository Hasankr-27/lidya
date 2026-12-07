namespace PortfolioSim.Domain.Modeller;

/// <summary>
/// Bir dış API'nin, kullanılan anahtarın planında KAPALI olduğu öğrenilmiş ucu (ör. Finnhub "stock/price-target"
/// ücretsiz planda HTTP 403 döndürür). Veritabanında saklanır; böylece uygulama her açılışta aynı uca boşuna istek atmaz.
/// Anahtarın kendisi saklanmaz, yalnızca kısa bir izi (özetinin ilk karakterleri): anahtar değişirse (ör. ücretli plana
/// geçildiyse) iz tutmaz ve uç yeniden denenir.
/// </summary>
public class KapaliUc
{
    public const int SaglayiciEnUzun = 30;
    public const int UcEnUzun = 60;
    public const int AnahtarIziUzunlugu = 12;

    public int Id { get; private set; }

    /// <summary>API'nin adı, örn. "Finnhub".</summary>
    public string Saglayici { get; private set; } = string.Empty;

    /// <summary>Uç yolu, örn. "stock/price-target".</summary>
    public string Uc { get; private set; } = string.Empty;

    /// <summary>Kapalı cevabını veren anahtarın izi (SHA-256 özetinin ilk 12 onaltılık karakteri).</summary>
    public string AnahtarIzi { get; private set; } = string.Empty;

    /// <summary>Sunucunun döndürdüğü HTTP kodu (403).</summary>
    public int HttpKodu { get; private set; }

    /// <summary>Ucun kapalı olduğunun son doğrulandığı an, UTC. Yeniden deneme süresi buradan sayılır.</summary>
    public DateTime DogrulamaZamani { get; private set; }

    // EF Core için parametresiz constructor.
    protected KapaliUc()
    {
    }

    public KapaliUc(string saglayici, string uc, string anahtarIzi, int httpKodu, DateTime dogrulamaZamani)
    {
        if (string.IsNullOrWhiteSpace(saglayici) || saglayici.Length > SaglayiciEnUzun)
            throw new ArgumentException($"Sağlayıcı adı boş olamaz ve en fazla {SaglayiciEnUzun} karakter olabilir.", nameof(saglayici));
        if (string.IsNullOrWhiteSpace(uc) || uc.Length > UcEnUzun)
            throw new ArgumentException($"Uç boş olamaz ve en fazla {UcEnUzun} karakter olabilir.", nameof(uc));

        Saglayici = saglayici;
        Uc = uc;
        Guncelle(anahtarIzi, httpKodu, dogrulamaZamani);
    }

    /// <summary>Uç yeniden denendi ve yine kapalı çıktı (ya da başka bir anahtarla kapalı çıktı).</summary>
    public void Guncelle(string anahtarIzi, int httpKodu, DateTime dogrulamaZamani)
    {
        if (string.IsNullOrWhiteSpace(anahtarIzi) || anahtarIzi.Length > AnahtarIziUzunlugu)
            throw new ArgumentException($"Anahtar izi boş olamaz ve en fazla {AnahtarIziUzunlugu} karakter olabilir.", nameof(anahtarIzi));

        AnahtarIzi = anahtarIzi;
        HttpKodu = httpKodu;
        DogrulamaZamani = dogrulamaZamani;
    }
}
