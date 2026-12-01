using PortfolioSim.Domain.Enums;

namespace PortfolioSim.UI.Sunum;

/// <summary>Emir verilmeden önce kullanıcıya gösterilen tahmin.</summary>
/// <param name="Adet">Alınacak / satılacak miktar.</param>
/// <param name="Tutar">Adet × fiyat, hesap para biriminde (komisyonsuz).</param>
/// <param name="Komisyon">Tahmini komisyon, hesap para biriminde.</param>
/// <param name="NetTutar">Alışta ödenecek (tutar + komisyon), satışta eline geçecek (tutar − komisyon).</param>
/// <param name="KalanNakit">İşlem gerçekleşirse hesapta kalacak nakit.</param>
public sealed record EmirOnizlemesi(decimal Adet, decimal Tutar, decimal Komisyon, decimal NetTutar, decimal KalanNakit)
{
    /// <summary>Alışta nakit yetmiyorsa true (emir motoru bu emri iptal eder).</summary>
    public bool NakitYetersiz => KalanNakit < 0;
}

/// <summary>
/// Emir formundaki ÖNİZLEME hesapları. Yalnızca kullanıcıya yol göstermek içindir: asıl tutar, komisyon ve
/// bakiye kontrolü emir gerçekleşirken EmirMotoru'nda (Business) yapılır. Fiyat o ana kadar değişebileceği için
/// burada çıkan değerler "yaklaşık"tır.
///
/// Tüm fiyatlar HESAP para birimine çevrilmiş olarak verilir (çeviri Business'taki IKurServisi ile yapılır).
/// </summary>
public static class EmirOnizleyici
{
    /// <summary>
    /// Verilen tutarla (komisyon dahil) kaç adet alınabileceğini hesaplar.
    /// Hisselerde tam adet (aşağı yuvarlanır), dövizde 2 ondalığa kadar kesirli adet (yine aşağı).
    /// Aşağı yuvarlama, tutarın aşılmamasını garanti eder.
    /// </summary>
    /// <param name="tutar">Kullanıcının harcamak istediği tutar (hesap para biriminde).</param>
    /// <param name="birimFiyat">1 adedin fiyatı, hesap para biriminde.</param>
    public static decimal TutardanAdet(decimal tutar, decimal birimFiyat, decimal komisyonOrani, VarlikTuru tur)
    {
        if (tutar <= 0 || birimFiyat <= 0)
            return 0;

        decimal hamAdet = tutar / (birimFiyat * (1m + komisyonOrani));
        return tur == VarlikTuru.Hisse
            ? decimal.Floor(hamAdet)
            : decimal.Floor(hamAdet * 100m) / 100m;
    }

    /// <summary>Adet ve fiyattan tahmini tutar, komisyon ve işlem sonrası nakdi hesaplar (EmirMotoru ile aynı yuvarlama).</summary>
    public static EmirOnizlemesi Hesapla(EmirYonu yon, decimal adet, decimal birimFiyat, decimal komisyonOrani, decimal mevcutNakit)
    {
        decimal tutar = ParaYuvarla(adet * birimFiyat);
        decimal komisyon = ParaYuvarla(tutar * komisyonOrani);

        return yon == EmirYonu.Al
            ? new EmirOnizlemesi(adet, tutar, komisyon, tutar + komisyon, mevcutNakit - (tutar + komisyon))
            : new EmirOnizlemesi(adet, tutar, komisyon, tutar - komisyon, mevcutNakit + (tutar - komisyon));
    }

    private static decimal ParaYuvarla(decimal tutar) => Math.Round(tutar, 2, MidpointRounding.AwayFromZero);
}
