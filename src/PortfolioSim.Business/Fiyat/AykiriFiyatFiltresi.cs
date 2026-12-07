namespace PortfolioSim.Business.Fiyat;

/// <summary>Aykırı fiyat filtresinin ayarları (yapılandırılabilir eşik).</summary>
/// <param name="EsikOrani">
/// Bir önceki geçerli fiyattan en fazla bu oranda sapma normal sayılır (0.10 = %10). Üstü aykırıdır.
/// </param>
/// <param name="OnaySayisi">
/// Art arda bu kadar aykırı fiyat gelirse ve bunlar KENDİ aralarında tutarlıysa (birbirinden eşik kadar
/// uzak değilse) yeni seviye gerçek kabul edilir. Böylece fiyat gerçekten sıçradığında (uzun aradan sonra açılış,
/// bölünme) filtre eski fiyata sonsuza dek kilitlenip kalmaz.
/// </param>
public sealed record AykiriFiyatAyarlari(decimal EsikOrani = 0.10m, int OnaySayisi = 3)
{
    public static AykiriFiyatAyarlari Varsayilan { get; } = new();

    /// <summary>Eşiği dışarıdan değiştirmek için ortam değişkeni: oran olarak, ör. 0.15 (= %15).</summary>
    public const string EsikOrtamDegiskeni = "PORTFOYSIM_AYKIRI_ESIK";

    /// <summary>
    /// Ayarları ortam değişkeninden okur (<see cref="EsikOrtamDegiskeni"/>). Tanımlı değilse ya da geçersizse
    /// (sayı değil, 0 veya altı, 1'den büyük) varsayılan %10 kullanılır; uygulama bu yüzden açılmamazlık etmez.
    /// </summary>
    public static AykiriFiyatAyarlari OrtamdanOku(Func<string, string?>? ortam = null)
    {
        string? deger = (ortam ?? Environment.GetEnvironmentVariable)(EsikOrtamDegiskeni);
        return decimal.TryParse(deger, System.Globalization.NumberStyles.Number,
                   System.Globalization.CultureInfo.InvariantCulture, out var esik) && esik > 0 && esik <= 1
            ? Varsayilan with { EsikOrani = esik }
            : Varsayilan;
    }

    /// <summary>Geçersiz ayarla filtre kurulmasın: eşik 0'dan büyük olmalı, onay en az 1.</summary>
    public void Dogrula()
    {
        if (EsikOrani <= 0)
            throw new ArgumentOutOfRangeException(nameof(EsikOrani), "Aykırı fiyat eşiği sıfırdan büyük olmalı.");
        if (OnaySayisi < 1)
            throw new ArgumentOutOfRangeException(nameof(OnaySayisi), "Onay sayısı en az 1 olmalı.");
    }
}

/// <summary>Filtrenin bir fiyat için kararı.</summary>
/// <param name="Kabul">Fiyat geçerli mi (kaydedilir/kullanılır)?</param>
/// <param name="Fiyat">Kullanılacak fiyat: kabulde gelen fiyat, retteyse son geçerli fiyat.</param>
/// <param name="Aciklama">Ret ya da "yeni seviye kabul edildi" durumunda günlüğe yazılacak açıklama; normal durumda null.</param>
public sealed record AykiriFiyatKarari(bool Kabul, decimal Fiyat, string? Aciklama);

/// <summary>
/// Bozuk tek-tick fiyatları (ör. kaynak hatasında yedeğe düşüp örnek başlangıç fiyatı gelmesi) ayıklar.
/// Her anahtar (sembol ya da varlık) için son geçerli fiyatı tutar; yeni fiyat bundan eşikten fazla saparsa reddeder
/// ve son geçerli fiyatı döndürür.
///
/// Kilitlenmeye karşı: art arda <see cref="AykiriFiyatAyarlari.OnaySayisi"/> aykırı fiyat gelir ve bunlar kendi aralarında
/// tutarlıysa, bu yeni seviye kabul edilir. Tek bir bozuk tick bu şartı sağlayamaz; kalıcı bir sıçrama sağlar.
/// Hiç istisna fırlatmaz: en kötü ihtimalle son geçerli fiyatı döndürür.
/// </summary>
public sealed class AykiriFiyatFiltresi
{
    private readonly Dictionary<string, decimal> _sonGecerli = new(StringComparer.OrdinalIgnoreCase);
    // Anahtar → art arda gelen aykırı fiyatların ilki ve kaç kez geldiği (yeni seviye adayı).
    private readonly Dictionary<string, (decimal Aday, int Sayi)> _adaylar = new(StringComparer.OrdinalIgnoreCase);

    public AykiriFiyatAyarlari Ayarlar { get; }

    public AykiriFiyatFiltresi(AykiriFiyatAyarlari? ayarlar = null)
    {
        Ayarlar = ayarlar ?? AykiriFiyatAyarlari.Varsayilan;
        Ayarlar.Dogrula();
    }

    /// <summary>Son geçerli fiyatı dışarıdan verir (ör. açılışta veritabanındaki son kayıt). Fiyat ≤ 0 ise yok sayılır.</summary>
    public void SonGecerliAyarla(string anahtar, decimal fiyat)
    {
        if (fiyat > 0)
            _sonGecerli[anahtar] = fiyat;
        _adaylar.Remove(anahtar);
    }

    /// <summary>Anahtarın son geçerli fiyatı; henüz yoksa null.</summary>
    public decimal? SonGecerli(string anahtar) => _sonGecerli.TryGetValue(anahtar, out var f) ? f : null;

    /// <summary>İki fiyat arasındaki göreli sapma: |yeni / önceki − 1|.</summary>
    public static decimal Sapma(decimal onceki, decimal yeni) => onceki <= 0 ? 0 : Math.Abs(yeni / onceki - 1m);

    /// <summary>Yeni fiyatı değerlendirir ve son geçerli fiyatı buna göre günceller.</summary>
    public AykiriFiyatKarari Degerlendir(string anahtar, decimal fiyat)
    {
        if (!_sonGecerli.TryGetValue(anahtar, out var onceki))
        {
            // Karşılaştıracak fiyat yok: ilk fiyat kabul edilir (sıfır/negatif hariç).
            if (fiyat <= 0)
                return new AykiriFiyatKarari(false, fiyat, $"{anahtar}: geçersiz fiyat ({fiyat}) yok sayıldı");
            _sonGecerli[anahtar] = fiyat;
            return new AykiriFiyatKarari(true, fiyat, null);
        }

        decimal sapma = Sapma(onceki, fiyat);
        if (fiyat > 0 && sapma <= Ayarlar.EsikOrani)
        {
            _sonGecerli[anahtar] = fiyat;
            _adaylar.Remove(anahtar);
            return new AykiriFiyatKarari(true, fiyat, null);
        }

        if (fiyat <= 0)
            return new AykiriFiyatKarari(false, onceki, $"{anahtar}: geçersiz fiyat ({fiyat}) reddedildi, son geçerli {onceki} korunuyor");

        // Aykırı. Önceki aykırılarla tutarlıysa yeni seviye adayının sayacı artar, değilse aday baştan başlar.
        int sayi = _adaylar.TryGetValue(anahtar, out var aday) && Sapma(aday.Aday, fiyat) <= Ayarlar.EsikOrani
            ? aday.Sayi + 1
            : 1;
        decimal ilkAday = sayi == 1 ? fiyat : aday.Aday;

        if (sayi >= Ayarlar.OnaySayisi)
        {
            _sonGecerli[anahtar] = fiyat;
            _adaylar.Remove(anahtar);
            return new AykiriFiyatKarari(true, fiyat,
                $"{anahtar}: {sayi} ardışık tutarlı fiyat geldi, yeni seviye {fiyat} kabul edildi (önceki {onceki}, sapma %{sapma * 100:0.#})");
        }

        _adaylar[anahtar] = (ilkAday, sayi);
        return new AykiriFiyatKarari(false, onceki,
            $"{anahtar}: aykırı fiyat {fiyat} reddedildi (son geçerli {onceki}, sapma %{sapma * 100:0.#} > eşik %{Ayarlar.EsikOrani * 100:0.#})");
    }
}
