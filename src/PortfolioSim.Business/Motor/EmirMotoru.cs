using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Motor;

/// <summary>
/// Emirleri güncel fiyatla kontrol eder; koşulu sağlayanı gerçekleştirir.
/// Tutarı hesap para birimine çevirir, bakiyeyi ve pozisyonu günceller, Islem kaydı üretir.
/// Her emir ayrı işlenir: bir emirdeki hata diğerlerini durdurmaz, sonucu IsleyisSonucu olarak döner.
/// </summary>
public class EmirMotoru
{
    private readonly IFiyatSaglayici _fiyatSaglayici;
    private readonly IKurServisi _kurServisi;
    private readonly decimal _komisyonOrani;
    private readonly List<Emir> _bekleyenEmirler = new();

    /// <summary>Bir işlemin hesap para biriminde en az tutarı (1 kuruş). Altına yuvarlanan emir reddedilir.</summary>
    public const decimal EnKucukTutar = 0.01m;

    /// <summary>Kullanıcı bekleyen emri kendisi iptal ettiğinde saklanan neden.</summary>
    public const string KullaniciIptalNedeni = "Kullanıcı iptal etti";

    /// <summary>Bellekte takip edilen bekleyen emirler (veritabanı kullanılmadığında).</summary>
    public IReadOnlyList<Emir> BekleyenEmirler => _bekleyenEmirler;

    /// <param name="komisyonOrani">İşlem tutarının yüzde kaçı komisyon (0.001 = binde 1). Varsayılan komisyonsuz.</param>
    public EmirMotoru(IFiyatSaglayici fiyatSaglayici, IKurServisi kurServisi, decimal komisyonOrani = 0m)
    {
        if (komisyonOrani < 0 || komisyonOrani >= 1)
            throw new ArgumentOutOfRangeException(nameof(komisyonOrani), "Komisyon oranı 0 ile 1 arasında olmalı.");

        _fiyatSaglayici = fiyatSaglayici;
        _kurServisi = kurServisi;
        _komisyonOrani = komisyonOrani;
    }

    /// <summary>Emri bellekteki bekleyenler listesine ekler. Zaten sonuçlanmış emir eklenemez.</summary>
    public void EmirEkle(Emir emir)
    {
        if (emir.Durum != EmirDurumu.Bekliyor)
            throw new GecersizEmirException("Sadece bekleyen emirler motora eklenebilir.");
        _bekleyenEmirler.Add(emir);
    }

    /// <summary>Kullanıcının bekleyen bir emri iptal etmesi.</summary>
    public void EmirIptalEt(Emir emir)
    {
        emir.IptalEt(KullaniciIptalNedeni);
        _bekleyenEmirler.Remove(emir);
    }

    /// <summary>
    /// Bellekteki bekleyen emirleri güncel fiyatlarla işler. Sonuçlanan (gerçekleşen/iptal edilen) emirler listeden çıkar.
    /// </summary>
    public async Task<IReadOnlyList<IsleyisSonucu>> BekleyenleriIsleAsync()
    {
        // Aynı varlık için birden çok emir varsa fiyatı bu turda bir kez istiyoruz (API çağrısı tasarrufu).
        var fiyatOnbellegi = new Dictionary<string, decimal>();
        var sonuclar = new List<IsleyisSonucu>();

        // ToList(): döngüde asıl listeden sildiğimiz için kopya üzerinde dönüyoruz.
        foreach (var emir in _bekleyenEmirler.ToList())
        {
            var sonuc = await EmirIsleAsync(emir, fiyatOnbellegi);
            sonuclar.Add(sonuc);
            if (emir.Durum != EmirDurumu.Bekliyor)
                _bekleyenEmirler.Remove(emir);
        }

        return sonuclar;
    }

    /// <summary>
    /// Verilen fiyatla (varlığın para biriminde) bellekteki o varlığa ait bekleyen emirleri işler.
    /// Testler fiyatı doğrudan verebilsin diye public.
    /// </summary>
    public IReadOnlyList<IsleyisSonucu> FiyatIleIsle(Varlik varlik, decimal guncelFiyat)
    {
        var sonuclar = new List<IsleyisSonucu>();

        foreach (var emir in _bekleyenEmirler.Where(e => e.Varlik.Sembol == varlik.Sembol).ToList())
        {
            sonuclar.Add(EmirIsle(emir, guncelFiyat));
            if (emir.Durum != EmirDurumu.Bekliyor)
                _bekleyenEmirler.Remove(emir);
        }

        return sonuclar;
    }

    /// <summary>Tek bir emrin fiyatını alıp işler. Fiyat alınamazsa emir "işlenemedi" olur ve beklemede kalır.</summary>
    public async Task<IsleyisSonucu> EmirIsleAsync(Emir emir, IDictionary<string, decimal>? fiyatOnbellegi = null)
    {
        decimal fiyat;
        try
        {
            fiyat = await FiyatAlAsync(emir.Varlik, fiyatOnbellegi);
        }
        catch (PortfoySimException ex)
        {
            return new IsleyisSonucu(emir, IsleyisDurumu.Islenemedi, HataMesaji: ex.Message);
        }
        catch (Exception ex)
        {
            // FiyatAlAsync zaten her hatayı çevirir; bu blok yalnızca bir güvenlik ağı.
            return new IsleyisSonucu(emir, IsleyisDurumu.Islenemedi, HataMesaji: $"Fiyat alınamadı: {ex.Message}");
        }

        return EmirIsle(emir, fiyat);
    }

    /// <summary>
    /// Tek bir emri verilen fiyatla işler. HİÇBİR hata dışarı taşmaz; sonuç olarak döner. Böylece bir emirdeki
    /// sorun döngüyü kırıp diğer emirleri (başka simülasyonlardakiler dahil) işlenemez hale getiremez.
    /// </summary>
    public IsleyisSonucu EmirIsle(Emir emir, decimal guncelFiyat)
    {
        if (emir.Durum != EmirDurumu.Bekliyor)
            return new IsleyisSonucu(emir, IsleyisDurumu.Islenemedi, HataMesaji: $"Emir {emir.Durum} durumunda, işlenemez.");

        try
        {
            // Veritabanından okunan eski bir emir bugünkü kurallara uymuyorsa (örn. çok büyük adet) işlenmez.
            if (emir.KuralIhlali() is { } ihlal)
                throw new GecersizEmirException(ihlal);

            if (!emir.KosulSaglandiMi(guncelFiyat))
                return new IsleyisSonucu(emir, IsleyisDurumu.Bekliyor);

            var islem = EmriGerceklestir(emir, guncelFiyat);
            return new IsleyisSonucu(emir, IsleyisDurumu.Gerceklesti, islem);
        }
        catch (Exception ex) when (ex is YetersizBakiyeException or YetersizPozisyonException or GecersizEmirException)
        {
            // KARAR: Bakiye veya pozisyon yetmeyen ya da kurala uymayan emir İPTAL edilir, beklemede bırakılmaz.
            // Gerçek aracı kurumlar da karşılığı olmayan emri reddeder; beklemede kalsaydı her turda aynı hatayı
            // tekrar üretirdi. Hesap hiç değişmez, çünkü Hesap önce kontrol edip sonra değiştirir.
            emir.IptalEt(ex.Message);
            return new IsleyisSonucu(emir, IsleyisDurumu.IptalEdildi, HataMesaji: ex.Message);
        }
        catch (PortfoySimException ex)
        {
            // Kur bulunamadı gibi GEÇİCİ hatalar: emir iptal edilmez, sonraki turda tekrar denenir.
            return new IsleyisSonucu(emir, IsleyisDurumu.Islenemedi, HataMesaji: ex.Message);
        }
        catch (Exception ex)
        {
            // BEKLENMEYEN hata (taşma, programlama hatası...): emir beklemede kalırsa her turda aynı hatayı verir
            // ("zehirli emir"). Bu yüzden iptal edilir ve nedeni saklanır. Hesap değişmemiştir: tutar ve kontroller
            // EmriGerceklestir'de hesaba dokunmadan ÖNCE hesaplanır.
            string neden = $"Beklenmeyen hata nedeniyle iptal edildi ({ex.GetType().Name}: {ex.Message})";
            if (emir.Durum == EmirDurumu.Bekliyor)
                emir.IptalEt(neden);
            return new IsleyisSonucu(emir, IsleyisDurumu.IptalEdildi, HataMesaji: neden);
        }
    }

    /// <summary>
    /// Emir veritabanına YAZILMADAN önce yapılan kontrol: kurallar (adet sınırı, hissede tam adet...) ve
    /// güncel fiyatla tutarın en az <see cref="EnKucukTutar"/> olması. Uymayan emir GecersizEmirException ile reddedilir.
    /// Fiyat o an alınamazsa tutar kontrolü atlanır; emir gerçekleşirken motor aynı kontrolü yine yapar.
    /// </summary>
    public async Task OnKontrolAsync(Emir emir)
    {
        if (emir.KuralIhlali() is { } ihlal)
            throw new GecersizEmirException(ihlal);

        decimal fiyat;
        try
        {
            fiyat = await FiyatAlAsync(emir.Varlik, fiyatOnbellegi: null);
        }
        catch (PortfoySimException)
        {
            return;
        }

        try
        {
            TutarHesapla(emir, fiyat);   // tutar çok küçükse GecersizEmirException
        }
        catch (KurBulunamadiException)
        {
            // Kur yoksa tutar bilinemez; karar gerçekleşme anına kalır.
        }
    }

    /// <summary>
    /// Emir verilmeden önce tahmini tutar ve komisyon (asistanın emir taslağı için). Emri DEĞİŞTİRMEZ, hesaba ve
    /// veritabanına dokunmaz. Kurallar ön kontroldekiyle aynıdır: kural ihlali ya da kuruşa yuvarlanınca sıfıra düşen
    /// tutar GecersizEmirException ile reddedilir. Fiyat ya da kur o an alınamazsa tahminin ilgili alanları boş kalır.
    /// </summary>
    public async Task<EmirTahmini> TahminEtAsync(Emir emir)
    {
        if (emir.KuralIhlali() is { } ihlal)
            throw new GecersizEmirException(ihlal);

        decimal? guncel;
        try
        {
            guncel = await FiyatAlAsync(emir.Varlik, fiyatOnbellegi: null);
        }
        catch (PortfoySimException)
        {
            guncel = null;
        }

        // Limit/stop emri belirlenen fiyattan, piyasa emri güncel fiyattan (çok biçimlilik: BelirlenenFiyat).
        decimal? birim = emir.BelirlenenFiyat ?? guncel;
        var tahmin = new EmirTahmini(emir.Yon, guncel, birim, emir.Varlik.ParaBirimi, null, null, emir.Hesap.ParaBirimi);
        if (birim is not { } fiyat)
            return tahmin;

        try
        {
            var (tutar, komisyon) = TutarHesapla(emir, fiyat);   // tutar çok küçükse GecersizEmirException
            return tahmin with { Tutar = tutar, Komisyon = komisyon };
        }
        catch (KurBulunamadiException)
        {
            return tahmin;
        }
    }

    /// <summary>Emri uygular: tutarı hesap para birimine çevirir, hesabı günceller, emri gerçekleşti işaretler.</summary>
    private Islem EmriGerceklestir(Emir emir, decimal fiyat)
    {
        var hesap = emir.Hesap;

        // Önce HESAPLA (hata çıkarsa hesap henüz hiç değişmemiştir), sonra uygula.
        var (tutar, komisyon) = TutarHesapla(emir, fiyat);

        if (emir.Yon == EmirYonu.Al)
            hesap.AlisUygula(emir.Varlik, emir.Adet, tutar + komisyon);
        else
            hesap.SatisUygula(emir.Varlik, emir.Adet, tutar - komisyon);

        emir.Gerceklestir();
        return new Islem(emir, fiyat, tutar, komisyon);
    }

    /// <summary>
    /// İşlem tutarı ve komisyon, hesap para biriminde ve kuruşa yuvarlanmış. Fiyat varlığın para biriminde gelir;
    /// hesap başka para birimindeyse çevrilir (örn. AAPL USD → TRY hesap). Tutar kuruşa yuvarlanınca sıfıra
    /// düşüyorsa (örn. 0,01 adet JPYTRY) emir reddedilir: sıfır tutarlı işlem anlamsızdır ve hesabı bozar.
    /// </summary>
    private (decimal Tutar, decimal Komisyon) TutarHesapla(Emir emir, decimal fiyat)
    {
        var paraBirimi = emir.Hesap.ParaBirimi;
        decimal tutar = ParaYuvarla(_kurServisi.Cevir(emir.Adet * fiyat, emir.Varlik.ParaBirimi, paraBirimi));
        if (tutar < EnKucukTutar)
            throw new GecersizEmirException(
                $"Tutar çok küçük ({tutar:N2} {paraBirimi}); işlem tutarı en az {EnKucukTutar:N2} {paraBirimi} olmalı. " +
                $"{emir.Varlik.Sembol} için adedi artırın.");

        decimal komisyon = ParaYuvarla(tutar * _komisyonOrani);
        return (tutar, komisyon);
    }

    /// <summary>
    /// Sağlayıcıdan fiyat alır. Sağlayıcının kendi hatası ne olursa olsun (ağ, zaman aşımı...)
    /// FiyatAlinamadiException'a çevrilir; böylece motor sadece kendi hata türlerini bilir.
    /// </summary>
    private async Task<decimal> FiyatAlAsync(Varlik varlik, IDictionary<string, decimal>? fiyatOnbellegi)
    {
        if (fiyatOnbellegi is not null && fiyatOnbellegi.TryGetValue(varlik.Sembol, out var onbellektekiFiyat))
            return onbellektekiFiyat;

        decimal fiyat;
        try
        {
            fiyat = await _fiyatSaglayici.GuncelFiyatAlAsync(varlik);
        }
        catch (PortfoySimException)
        {
            throw;   // zaten bizim hata türümüz
        }
        catch (Exception ex)
        {
            throw new FiyatAlinamadiException(varlik.Sembol, ex.Message, ex);
        }

        if (fiyat <= 0)
            throw new FiyatAlinamadiException(varlik.Sembol, "fiyat sıfır veya negatif geldi");

        if (fiyatOnbellegi is not null)
            fiyatOnbellegi[varlik.Sembol] = fiyat;
        return fiyat;
    }

    private static decimal ParaYuvarla(decimal tutar) => Math.Round(tutar, 2, MidpointRounding.AwayFromZero);
}
