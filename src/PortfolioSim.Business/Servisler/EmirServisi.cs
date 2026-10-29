using PortfolioSim.Business.Motor;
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
    private readonly IslemDeposu _islemler;
    private readonly KayitBirimi _kayitBirimi;
    private readonly EmirMotoru _motor;

    public EmirServisi(EmirDeposu emirler, IslemDeposu islemler, KayitBirimi kayitBirimi, EmirMotoru motor)
    {
        _emirler = emirler;
        _islemler = islemler;
        _kayitBirimi = kayitBirimi;
        _motor = motor;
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

    // ---- Emirleri işle ----

    /// <summary>
    /// Veritabanındaki bekleyen emirleri güncel fiyatla işler ve sonucu kaydeder.
    /// Her emir AYRI bir kaydetme biriminde yazılır: emrin durumu, hesap bakiyesi, pozisyon ve
    /// işlem kaydı ya birlikte kaydedilir ya hiçbiri. Bir emirdeki hata diğerlerini durdurmaz.
    /// </summary>
    public async Task<IReadOnlyList<IsleyisSonucu>> BekleyenleriIsleAsync()
    {
        var fiyatOnbellegi = new Dictionary<string, decimal>();   // aynı varlığın fiyatı bu turda bir kez alınır
        var sonuclar = new List<IsleyisSonucu>();

        foreach (var emir in _emirler.BekleyenleriGetir())
        {
            // Motor emri bellekte işler (bakiye, pozisyon, emir durumu değişir) ve sonucu döner.
            var sonuc = await _motor.EmirIsleAsync(emir, fiyatOnbellegi);

            // Sadece gerçekleşen veya iptal edilen emirde veritabanına yazılacak bir şey var.
            if (sonuc.Durum is IsleyisDurumu.Gerceklesti or IsleyisDurumu.IptalEdildi)
            {
                try
                {
                    // Bellekteki tüm değişiklikler + yeni işlem kaydı tek SaveChanges, tek transaction.
                    _kayitBirimi.TekSeferdeKaydet(() =>
                    {
                        if (sonuc.Islem is not null)
                            _islemler.Ekle(sonuc.Islem);
                    });
                }
                catch (VeriKaydedilemediException ex)
                {
                    // Veritabanı değişmedi (geri alındı). Bellekteki nesneler artık veritabanıyla uyuşmuyor ve
                    // KayitBirimi takibi temizledi; kalan emirler sonraki turda veritabanından yeniden okunur.
                    sonuclar.Add(sonuc with { Durum = IsleyisDurumu.Islenemedi, Islem = null, HataMesaji = ex.Message });
                    break;
                }
            }

            sonuclar.Add(sonuc);
        }

        return sonuclar;
    }
}
