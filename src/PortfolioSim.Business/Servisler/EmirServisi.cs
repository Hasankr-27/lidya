using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Business.Servisler;

/// <summary>Emirler için CRUD. Emirlerin gerçekleştirilmesi de bu servis üzerinden yapılır.</summary>
public class EmirServisi
{
    private readonly EmirDeposu _emirler;
    private readonly KayitBirimi _kayitBirimi;

    public EmirServisi(EmirDeposu emirler, KayitBirimi kayitBirimi)
    {
        _emirler = emirler;
        _kayitBirimi = kayitBirimi;
    }

    // ---- Oluştur ----

    /// <summary>
    /// Yeni emri kaydeder. Emrin hesabı ve varlığı, aynı oturumdaki servislerden alınmış nesneler olmalıdır
    /// (HesapServisi.Getir, VarlikServisi.SembolIleGetir); emir doğrulaması emrin kendi constructor'ında yapılır.
    /// </summary>
    public Emir EmirVer(Emir emir)
    {
        if (emir.Durum != EmirDurumu.Bekliyor)
            throw new GecersizEmirException("Sadece bekleyen bir emir verilebilir.");

        _kayitBirimi.TekSeferdeKaydet(() => _emirler.Ekle(emir));
        return emir;
    }

    // ---- Oku ----

    public IReadOnlyList<Emir> BekleyenleriListele() => _emirler.BekleyenleriGetir();

    public IReadOnlyList<Emir> HesabinEmirleri(int hesapId) => _emirler.HesabinEmirleri(hesapId);

    public Emir Getir(int emirId) =>
        _emirler.IdIleGetir(emirId) ?? throw new KayitBulunamadiException("Emir", emirId);

    // ---- Güncelle ----

    /// <summary>
    /// Emrin değiştirilebilen tek özelliği durumudur: kullanıcı bekleyen emri iptal edebilir.
    /// Adet veya fiyat değiştirmek isteyen, emri iptal edip yenisini verir (gerçek borsalardaki gibi).
    /// </summary>
    public void IptalEt(int emirId)
    {
        var emir = Getir(emirId);
        _kayitBirimi.TekSeferdeKaydet(() =>
        {
            emir.IptalEt();   // sadece Bekliyor durumunda çalışır
            _emirler.Guncelle(emir);
        });
    }

    // ---- Sil ----

    /// <summary>Gerçekleşmiş emir silinemez, çünkü işlem geçmişi ona bağlıdır.</summary>
    public void Sil(int emirId)
    {
        var emir = Getir(emirId);
        if (emir.Durum == EmirDurumu.Gerceklesti)
            throw new IslemReddedildiException("Gerçekleşmiş emir silinemez; işlem geçmişine bağlı.");

        _kayitBirimi.TekSeferdeKaydet(() => _emirler.Sil(emir));
    }
}
