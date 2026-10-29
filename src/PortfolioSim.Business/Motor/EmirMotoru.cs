using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Motor;

/// <summary>
/// Bekleyen emirleri güncel fiyatla kontrol eder; koşulu sağlayanı gerçekleştirir.
/// Tutarı hesap para birimine çevirir, bakiyeyi ve pozisyonu günceller, Islem kaydı üretir.
/// </summary>
public class EmirMotoru
{
    private readonly IFiyatSaglayici _fiyatSaglayici;
    private readonly IKurServisi _kurServisi;
    private readonly decimal _komisyonOrani;

    private readonly List<Emir> _bekleyenEmirler = new();
    private readonly List<Islem> _islemler = new();
    private readonly List<string> _uyarilar = new();

    public IReadOnlyList<Emir> BekleyenEmirler => _bekleyenEmirler;
    public IReadOnlyList<Islem> Islemler => _islemler;

    /// <summary>Gerçekleştirilemeyip iptal edilen emirlerin nedenleri.</summary>
    public IReadOnlyList<string> Uyarilar => _uyarilar;

    /// <param name="komisyonOrani">İşlem tutarının yüzde kaçı komisyon (0.001 = binde 1). Varsayılan komisyonsuz.</param>
    public EmirMotoru(IFiyatSaglayici fiyatSaglayici, IKurServisi kurServisi, decimal komisyonOrani = 0m)
    {
        if (komisyonOrani < 0 || komisyonOrani >= 1)
            throw new ArgumentOutOfRangeException(nameof(komisyonOrani), "Komisyon oranı 0 ile 1 arasında olmalı.");

        _fiyatSaglayici = fiyatSaglayici;
        _kurServisi = kurServisi;
        _komisyonOrani = komisyonOrani;
    }

    /// <summary>Emri bekleyenler listesine ekler. Zaten sonuçlanmış emir eklenemez.</summary>
    public void EmirEkle(Emir emir)
    {
        if (emir.Durum != EmirDurumu.Bekliyor)
            throw new GecersizEmirException("Sadece bekleyen emirler motora eklenebilir.");
        _bekleyenEmirler.Add(emir);
    }

    /// <summary>Kullanıcının bekleyen bir emri iptal etmesi.</summary>
    public void EmirIptalEt(Emir emir)
    {
        emir.IptalEt();
        _bekleyenEmirler.Remove(emir);
    }

    /// <summary>
    /// Her varlık için fiyat sağlayıcıdan güncel fiyatı alır ve bekleyen emirleri işler.
    /// Gerçekleşen işlemleri döndürür.
    /// </summary>
    public async Task<IReadOnlyList<Islem>> BekleyenleriIsleAsync()
    {
        var yeniIslemler = new List<Islem>();

        // Aynı varlık için birden çok emir olsa da fiyatı bir kez istiyoruz (API çağrısı tasarrufu).
        var varliklar = _bekleyenEmirler
            .GroupBy(e => e.Varlik.Sembol)
            .Select(g => g.First().Varlik)
            .ToList();

        foreach (var varlik in varliklar)
        {
            decimal fiyat = await _fiyatSaglayici.GuncelFiyatAlAsync(varlik);
            yeniIslemler.AddRange(FiyatIleIsle(varlik, fiyat));
        }

        return yeniIslemler;
    }

    /// <summary>
    /// Verilen fiyatla (varlığın para biriminde) o varlığa ait bekleyen emirleri işler.
    /// Testler fiyatı doğrudan verebilsin diye ayrı ve public.
    /// </summary>
    public IReadOnlyList<Islem> FiyatIleIsle(Varlik varlik, decimal guncelFiyat)
    {
        var yeniIslemler = new List<Islem>();

        // ToList(): döngüde asıl listeden sildiğimiz için kopya üzerinde dönüyoruz.
        var adaylar = _bekleyenEmirler.Where(e => e.Varlik.Sembol == varlik.Sembol).ToList();

        foreach (var emir in adaylar)
        {
            if (!emir.KosulSaglandiMi(guncelFiyat))
                continue;

            try
            {
                var islem = EmriGerceklestir(emir, guncelFiyat);
                yeniIslemler.Add(islem);
                _islemler.Add(islem);
            }
            catch (Exception ex) when (ex is YetersizBakiyeException or YetersizPozisyonException)
            {
                // KARAR: Bakiye veya pozisyon yetmeyen emir İPTAL edilir, beklemede bırakılmaz.
                // Gerçek aracı kurumlar da karşılığı olmayan emri reddeder; beklemede kalsaydı her fiyat
                // adımında aynı hatayı tekrar üretirdi. Hesap hiç değişmez (Hesap önce kontrol edip sonra değiştirir),
                // nedeni Uyarilar listesine yazılır ve diğer emirlerin işlenmesi durmaz.
                emir.IptalEt();
                _uyarilar.Add($"{emir.Varlik.Sembol} {emir.Yon} emri iptal edildi: {ex.Message}");
            }

            _bekleyenEmirler.Remove(emir);
        }

        return yeniIslemler;
    }

    /// <summary>Emri uygular: tutarı hesap para birimine çevirir, hesabı günceller, emri gerçekleşti işaretler.</summary>
    private Islem EmriGerceklestir(Emir emir, decimal fiyat)
    {
        var hesap = emir.Hesap;

        // Fiyat varlığın para biriminde; hesap başka para birimindeyse çeviriyoruz (örn. AAPL USD → TRY hesap).
        decimal tutar = ParaYuvarla(_kurServisi.Cevir(emir.Adet * fiyat, emir.Varlik.ParaBirimi, hesap.ParaBirimi));
        decimal komisyon = ParaYuvarla(tutar * _komisyonOrani);

        if (emir.Yon == EmirYonu.Al)
            hesap.AlisUygula(emir.Varlik, emir.Adet, tutar + komisyon);
        else
            hesap.SatisUygula(emir.Varlik, emir.Adet, tutar - komisyon);

        emir.Gerceklestir();
        return new Islem(emir, fiyat, tutar, komisyon);
    }

    private static decimal ParaYuvarla(decimal tutar) => Math.Round(tutar, 2, MidpointRounding.AwayFromZero);
}
