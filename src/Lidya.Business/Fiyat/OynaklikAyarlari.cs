using System.Globalization;
using Lidya.Domain.Enums;

namespace Lidya.Business.Fiyat;

/// <summary>
/// Simüle fiyat hareketinin ayarları. Hepsi gerçek piyasa ölçeğinde verilir; tur başına değerler buradan türetilir.
///
/// 1) Oynaklık: her piyasanın GÜNLÜK standart sapması (büyük ABD hissesi ~%1,5, BIST hissesi ~%2,5, döviz ~%0,5).
///    Rastgele yürüyüşte sapma zamanın kareköküyle büyür; bu yüzden bir turun sapması
///        tur sapması = günlük sapma × √(tur dakikası / işlem günü dakikası)
///    olur. Örnek: ABD, 3 saniyelik (0,05 dakikalık) tur, 480 dakikalık gün → %1,5 × √(0,05/480) ≈ %0,015.
///
/// 2) Hız: bir akış turunun kaç dakikalık piyasa zamanına denk geldiği (TurDakikasi). Varsayılan GERÇEK ZAMAN:
///    tur, akış zamanlayıcısının aralığı kadardır (3000 ms = 0,05 dakika); uygulamada 1 dakika = 1 dakikalık piyasa.
///    Demo daha hızlı aksın isteniyorsa tek turun hareketi büyütülmez; bu değer artırılır, sapma da formülle doğru ölçeklenir.
///
/// 3) Referansa geri çekme: fiyat her turda gerçek referansa (Finnhub/TCMB; yoksa başlangıç fiyatı) doğru
///    biraz çekilir. Çekme gücü yarı ömürle verilir: "referanstan uzaklık bu kadar piyasa dakikasında yarıya iner".
///    Ayrıca fiyat referansın ±bant aralığından (döviz %2, hisse %5) dışarı çıkamaz.
/// </summary>
public sealed record OynaklikAyarlari
{
    /// <summary>Arayüzdeki fiyat akışı zamanlayıcısının aralığı (milisaniye): her tur bu kadar sürede bir döner.</summary>
    public const int AkisTuruMilisaniye = 3000;

    /// <summary>Gerçek zamanlı tur dakikası: zamanlayıcı aralığı dakikaya çevrilir (3000 ms → 0,05 dakika).</summary>
    public const decimal GercekZamanliTurDakikasi = AkisTuruMilisaniye / 60_000m;

    /// <summary>Bir akış turunun karşılık geldiği piyasa zamanı (dakika, ondalıklı olabilir). Varsayılan: gerçek zaman (0,05).</summary>
    public decimal TurDakikasi { get; init; } = GercekZamanliTurDakikasi;

    /// <summary>Bir işlem gününün uzunluğu (dakika). Günlük sapma bu süreye yayılır. Varsayılan 8 saat.</summary>
    public int IslemGunuDakikasi { get; init; } = 480;

    /// <summary>Referanstan uzaklığın yarıya indiği piyasa süresi (dakika). Varsayılan 4 saat.</summary>
    public int GeriCekmeYariOmruDakika { get; init; } = 240;

    /// <summary>Piyasa başına günlük standart sapma (0,015 = %1,5).</summary>
    public IReadOnlyDictionary<Piyasa, decimal> GunlukSapmalar { get; init; } = new Dictionary<Piyasa, decimal>
    {
        [Piyasa.ABD] = 0.015m,
        [Piyasa.BIST] = 0.025m,
        [Piyasa.Doviz] = 0.005m,
    };

    /// <summary>Piyasa başına referans bandı: fiyat referansın ±bu oranı dışına çıkamaz (0,05 = ±%5).</summary>
    public IReadOnlyDictionary<Piyasa, decimal> Bantlar { get; init; } = new Dictionary<Piyasa, decimal>
    {
        [Piyasa.ABD] = 0.05m,
        [Piyasa.BIST] = 0.05m,
        [Piyasa.Doviz] = 0.02m,
    };

    /// <summary>Uygulama ve testlerin kullandığı varsayılan ayarlar.</summary>
    public static OynaklikAyarlari Varsayilan { get; } = new();

    /// <summary>Tur dakikasını değiştiren ortam değişkeni (ör. 15 → her tur 15 dakikalık piyasa zamanı; 0,05 → gerçek zaman).</summary>
    public const string TurDakikasiOrtamDegiskeni = "PORTFOYSIM_TUR_DAKIKASI";

    /// <summary>
    /// Varsayılan ayarlar; PORTFOYSIM_TUR_DAKIKASI geçerli bir sayıysa (0'dan büyük, en çok 480) tur dakikası ondan alınır.
    /// Kültürden bağımsız okunur: ondalık ayırıcı virgül de nokta da olabilir ("0,05" ile "0.05" aynıdır).
    /// Geçersiz veya boş değer varsayılanı (gerçek zaman, 0,05 dakika) bırakır.
    /// </summary>
    public static OynaklikAyarlari OrtamdanOku(Func<string, string?>? ortam = null)
    {
        string? deger = (ortam ?? Environment.GetEnvironmentVariable)(TurDakikasiOrtamDegiskeni);
        return OndalikOku(deger) is decimal dakika && dakika > 0 && dakika <= Varsayilan.IslemGunuDakikasi
            ? Varsayilan with { TurDakikasi = dakika }
            : Varsayilan;
    }

    /// <summary>
    /// Metni kültürden bağımsız ondalık sayıya çevirir: virgül noktaya çevrilir, tek ayırıcı ondalık ayırıcıdır
    /// (binlik ayırıcı yoktur). Çevrilemezse null döner.
    /// </summary>
    private static decimal? OndalikOku(string? metin)
    {
        if (string.IsNullOrWhiteSpace(metin))
            return null;
        const NumberStyles bicim = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        return decimal.TryParse(metin.Replace(',', '.'), bicim, CultureInfo.InvariantCulture, out decimal sayi) ? sayi : null;
    }

    /// <summary>Bir turdaki standart sapma: günlük sapma × √(tur dakikası / işlem günü dakikası).</summary>
    public decimal TurSapmasi(Piyasa piyasa) =>
        GunlukSapmalar[piyasa] * (decimal)Math.Sqrt((double)TurDakikasi / IslemGunuDakikasi);

    /// <summary>
    /// Bir turda referansa doğru kapatılan uzaklık oranı: 1 − 0,5^(tur dakikası / yarı ömür).
    /// Örnek: 0,05 dakikalık tur, 240 dakikalık yarı ömür → her turda uzaklığın ~%0,014'ü kapanır.
    /// </summary>
    public decimal TurGeriCekmeOrani =>
        1m - (decimal)Math.Pow(0.5, (double)TurDakikasi / GeriCekmeYariOmruDakika);

    /// <summary>Ayarlar anlamsızsa (sıfır/negatif süre, eksik piyasa, aralık dışı oran) hata fırlatır.</summary>
    public void Dogrula()
    {
        if (TurDakikasi <= 0)
            throw new ArgumentOutOfRangeException(nameof(TurDakikasi), "Tur dakikası sıfırdan büyük olmalı.");
        if (IslemGunuDakikasi <= 0)
            throw new ArgumentOutOfRangeException(nameof(IslemGunuDakikasi), "İşlem günü dakikası sıfırdan büyük olmalı.");
        if (GeriCekmeYariOmruDakika <= 0)
            throw new ArgumentOutOfRangeException(nameof(GeriCekmeYariOmruDakika), "Yarı ömür sıfırdan büyük olmalı.");

        foreach (var piyasa in Enum.GetValues<Piyasa>())
        {
            if (!GunlukSapmalar.TryGetValue(piyasa, out var sapma) || sapma is <= 0 or >= 1)
                throw new ArgumentOutOfRangeException(nameof(GunlukSapmalar), $"{piyasa} için günlük sapma 0 ile 1 arasında olmalı.");
            if (!Bantlar.TryGetValue(piyasa, out var bant) || bant is <= 0 or >= 1)
                throw new ArgumentOutOfRangeException(nameof(Bantlar), $"{piyasa} için bant 0 ile 1 arasında olmalı.");
        }
    }
}
