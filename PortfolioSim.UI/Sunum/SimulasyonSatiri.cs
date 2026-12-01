using System.Globalization;
using PortfolioSim.Business.Servisler;

namespace PortfolioSim.UI.Sunum;

/// <summary>Üst paneldeki simülasyon seçicisinin (LookUpEdit) bir öğesi.</summary>
public record SimulasyonSecenegi(int Id, string Ad);

/// <summary>"Simülasyonlar" penceresindeki grid'in bir satırı: metinler gösterim için, "...Sayi" alanları sıralama için.</summary>
public class SimulasyonSatiri
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public int Id { get; init; }
    public string Ad { get; init; } = string.Empty;
    public string Durum { get; init; } = string.Empty;
    public string OlusturmaTarihi { get; init; } = string.Empty;
    public string ParaBirimi { get; init; } = string.Empty;
    public string Nakit { get; init; } = string.Empty;
    public string PortfoyDegeri { get; init; } = string.Empty;
    public int IslemSayisi { get; init; }

    public DateTime OlusturmaZamani { get; init; }
    public decimal NakitSayi { get; init; }
    public decimal PortfoyDegeriSayi { get; init; }

    public static SimulasyonSatiri Olustur(SimulasyonOzeti ozet, bool acik) => new()
    {
        Id = ozet.Id,
        Ad = ozet.Ad,
        Durum = acik ? "● Açık" : "",
        OlusturmaTarihi = ozet.OlusturmaZamani.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Tr),   // veritabanında UTC
        ParaBirimi = ozet.ParaBirimi.ToString(),
        Nakit = SatirDonusturucu.Para(ozet.Nakit, ozet.ParaBirimi),
        PortfoyDegeri = ozet.PortfoyDegeri is { } d ? SatirDonusturucu.Para(d, ozet.ParaBirimi) : "fiyat alınamadı",
        IslemSayisi = ozet.IslemSayisi,
        OlusturmaZamani = ozet.OlusturmaZamani,
        NakitSayi = ozet.Nakit,
        PortfoyDegeriSayi = ozet.PortfoyDegeri ?? 0m,
    };
}
