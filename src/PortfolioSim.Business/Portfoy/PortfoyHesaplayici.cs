using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Portfoy;

/// <summary>Pozisyonların güncel değerini ve kâr/zararını hesap para biriminde hesaplar.</summary>
public class PortfoyHesaplayici
{
    private readonly IFiyatSaglayici _fiyatSaglayici;
    private readonly IKurServisi _kurServisi;

    public PortfoyHesaplayici(IFiyatSaglayici fiyatSaglayici, IKurServisi kurServisi)
    {
        _fiyatSaglayici = fiyatSaglayici;
        _kurServisi = kurServisi;
    }

    public async Task<PortfoyOzeti> HesaplaAsync(Hesap hesap)
    {
        var degerler = new List<PozisyonDegeri>();

        foreach (var pozisyon in hesap.Pozisyonlar)
        {
            var varlik = pozisyon.Varlik;
            decimal fiyat = await _fiyatSaglayici.GuncelFiyatAlAsync(varlik);

            // Güncel değer = adet × fiyat, varlığın para biriminden hesabın para birimine çevrilmiş.
            decimal guncelDeger = Yuvarla(_kurServisi.Cevir(pozisyon.Adet * fiyat, varlik.ParaBirimi, hesap.ParaBirimi));
            decimal maliyet = Yuvarla(pozisyon.ToplamMaliyet);
            decimal karZarar = guncelDeger - maliyet;
            decimal yuzde = maliyet == 0 ? 0 : Yuvarla(karZarar / maliyet * 100m);

            degerler.Add(new PozisyonDegeri(
                varlik.Sembol, pozisyon.Adet, fiyat, varlik.ParaBirimi,
                pozisyon.OrtalamaMaliyet, maliyet, guncelDeger, karZarar, yuzde));
        }

        return new PortfoyOzeti(
            hesap.ParaBirimi,
            hesap.Bakiye,
            degerler,
            degerler.Sum(d => d.Maliyet),
            degerler.Sum(d => d.GuncelDeger),
            degerler.Sum(d => d.KarZarar));
    }

    private static decimal Yuvarla(decimal tutar) => Math.Round(tutar, 2, MidpointRounding.AwayFromZero);
}
