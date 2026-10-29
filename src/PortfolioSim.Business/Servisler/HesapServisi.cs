using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Servisler;

/// <summary>Hesaplar için CRUD ve para işlemleri. Arayüz veritabanına değil bu servise konuşur.</summary>
public class HesapServisi
{
    private readonly HesapDeposu _hesaplar;
    private readonly EmirDeposu _emirler;
    private readonly KayitBirimi _kayitBirimi;

    public HesapServisi(HesapDeposu hesaplar, EmirDeposu emirler, KayitBirimi kayitBirimi)
    {
        _hesaplar = hesaplar;
        _emirler = emirler;
        _kayitBirimi = kayitBirimi;
    }

    // ---- Oluştur (Create) ----

    public Hesap Olustur(string ad, ParaBirimi paraBirimi = ParaBirimi.TRY)
    {
        var hesap = new Hesap(ad, paraBirimi);   // ad doğrulaması Hesap'ın içinde
        _kayitBirimi.TekSeferdeKaydet(() => _hesaplar.Ekle(hesap));
        return hesap;
    }

    // ---- Oku (Read) ----

    public IReadOnlyList<Hesap> Listele() => _hesaplar.PozisyonlarlaListele();

    public Hesap Getir(int hesapId) =>
        _hesaplar.PozisyonlarlaGetir(hesapId) ?? throw new KayitBulunamadiException("Hesap", hesapId);

    // ---- Güncelle (Update) ----

    public void AdDegistir(int hesapId, string yeniAd)
    {
        var hesap = Getir(hesapId);
        _kayitBirimi.TekSeferdeKaydet(() =>
        {
            hesap.AdDegistir(yeniAd);
            _hesaplar.Guncelle(hesap);
        });
    }

    public void ParaYatir(int hesapId, decimal tutar)
    {
        var hesap = Getir(hesapId);
        _kayitBirimi.TekSeferdeKaydet(() => hesap.ParaYatir(tutar));
    }

    /// <summary>Bakiye yetmezse YetersizBakiyeException fırlar ve hiçbir şey kaydedilmez.</summary>
    public void ParaCek(int hesapId, decimal tutar)
    {
        var hesap = Getir(hesapId);
        _kayitBirimi.TekSeferdeKaydet(() => hesap.ParaCek(tutar));
    }

    // ---- Sil (Delete) ----

    /// <summary>Açık pozisyonu veya emir geçmişi olan hesap silinmez; geçmiş kayıtlar korunur.</summary>
    public void Sil(int hesapId)
    {
        var hesap = Getir(hesapId);

        if (hesap.Pozisyonlar.Count > 0)
            throw new IslemReddedildiException($"'{hesap.Ad}' hesabında açık pozisyon var, önce pozisyonları kapatın.");
        if (_emirler.HesabinEmriVarMi(hesapId))
            throw new IslemReddedildiException($"'{hesap.Ad}' hesabının emir geçmişi var, silinemez.");

        _kayitBirimi.TekSeferdeKaydet(() => _hesaplar.Sil(hesap));
    }
}
