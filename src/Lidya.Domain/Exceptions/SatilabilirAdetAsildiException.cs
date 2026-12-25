using System.Globalization;

namespace Lidya.Domain.Exceptions;

/// <summary>
/// Satış emri KAYDEDİLMEDEN önce reddedildi: istenen adet, satılabilir adetten fazla.
/// Satılabilir adet = pozisyon adedi − aynı varlıktaki bekleyen satış emirlerinin toplamı.
/// Mesaj kullanıcıya olduğu gibi gösterilir:
///   - pozisyon yoksa: "THYAO pozisyonunuz yok, satış emri verilemez."
///   - yetmiyorsa: "En fazla 4 adet satabilirsiniz (6 adet bekleyen satış emrinde)."
/// </summary>
public class SatilabilirAdetAsildiException : YetersizPozisyonException
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Aynı varlıkta bekleyen satış emirlerinin toplam adedi.</summary>
    public decimal BekleyenSatisAdedi { get; }

    /// <summary>Bu emirle en fazla satılabilecek adet.</summary>
    public decimal SatilabilirAdet { get; }

    public SatilabilirAdetAsildiException(string sembol, decimal pozisyonAdedi, decimal bekleyenSatisAdedi,
        decimal satilabilirAdet, decimal istenenAdet)
        : base(sembol, pozisyonAdedi, istenenAdet, Mesaj(sembol, pozisyonAdedi, bekleyenSatisAdedi, satilabilirAdet))
    {
        BekleyenSatisAdedi = bekleyenSatisAdedi;
        SatilabilirAdet = satilabilirAdet;
    }

    public static string Mesaj(string sembol, decimal pozisyonAdedi, decimal bekleyenSatisAdedi, decimal satilabilirAdet) =>
        pozisyonAdedi <= 0
            ? $"{sembol} pozisyonunuz yok, satış emri verilemez."
            : $"En fazla {Adet(satilabilirAdet)} adet satabilirsiniz ({Adet(bekleyenSatisAdedi)} adet bekleyen satış emrinde).";

    private static string Adet(decimal d) => d.ToString("#,0.##", Tr);
}
