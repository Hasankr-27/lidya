using System.Globalization;

namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Kullanıcının yazdığı metni sayıya çevirir ve anlaşılır Türkçe hata mesajı üretir.
/// Sadece BİÇİM kontrolü yapar (boş mu, sayı mı, pozitif mi); iş kuralları (bakiye yeterli mi vb.) Business'ta.
/// </summary>
public static class GirdiOkuyucu
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>
    /// Türkçe biçimde sayı okur: ondalık ayırıcı virgüldür ("2,5"). Nokta kabul edilmez,
    /// çünkü Türkçede nokta binlik ayraçtır ve "2.5" yanlışlıkla 25 okunabilirdi.
    /// </summary>
    public static bool SayiOku(string? metin, string alanAdi, out decimal sayi, out string? hata)
    {
        sayi = 0;
        hata = null;
        metin = (metin ?? "").Trim();

        if (metin.Length == 0)
        {
            hata = $"{alanAdi} boş bırakılamaz.";
            return false;
        }
        if (metin.Contains('.'))
        {
            hata = $"{alanAdi}: ondalık ayırıcı olarak virgül kullanın (örn. 2,5).";
            return false;
        }
        if (!decimal.TryParse(metin, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, Tr, out sayi))
        {
            hata = $"{alanAdi} geçerli bir sayı değil: \"{metin}\".";
            return false;
        }
        return true;
    }

    /// <summary>
    /// "25.000" veya "1.250.000,50" gibi DOĞRU gruplanmış binlik ayraçlarını siler. Gruplama yanlışsa
    /// ("1500.50", "2.5") metne dokunmaz; SayiOku onu "virgül kullanın" uyarısıyla reddeder.
    /// </summary>
    public static string BinlikAyraclariniTemizle(string? metin)
    {
        metin = (metin ?? "").Trim().Replace(" ", "");
        return BinlikDeseni.IsMatch(metin) ? metin.Replace(".", "") : metin;
    }

    private static readonly System.Text.RegularExpressions.Regex BinlikDeseni =
        new(@"^-?\d{1,3}(\.\d{3})+(,\d+)?$");

    /// <summary>Sıfırdan büyük bir tutar okur (para yatırma/çekme, başlangıç bakiyesi, tutarla alım).</summary>
    public static bool PozitifTutarOku(string? metin, string alanAdi, out decimal tutar, out string? hata)
    {
        if (!SayiOku(metin, alanAdi, out tutar, out hata))
            return false;

        if (tutar <= 0)
        {
            hata = tutar == 0 ? $"{alanAdi} sıfır olamaz." : $"{alanAdi} negatif olamaz.";
            return false;
        }
        if (decimal.Round(tutar, 2) != tutar)
        {
            hata = $"{alanAdi} en fazla 2 ondalık basamak içerebilir (kuruş).";
            return false;
        }
        if (tutar > 1_000_000_000m)
        {
            hata = $"{alanAdi} çok büyük (en fazla 1.000.000.000).";
            return false;
        }
        return true;
    }
}
