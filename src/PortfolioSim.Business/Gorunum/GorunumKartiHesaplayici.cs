using PortfolioSim.Business.Sirket;
using PortfolioSim.Business.YapayZeka;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Gorunum;

/// <summary>
/// Görünüm kartının bütün sayılarını hesaplar. Saf fonksiyonlar: ağ ve veritabanı yok, aynı girdi hep aynı sonucu verir
/// (bu yüzden kolayca test edilir). Kurallar:
///   - Analist eğilimi: "al + güçlü al" toplamın yarısından fazlaysa Olumlu ▲, "sat + güçlü sat" yarısından fazlaysa
///     Olumsuz ▼, ikisi de değilse Karışık.
///   - Fiyat hedefi farkı: (konsensüs hedef − güncel fiyat) / güncel fiyat × 100.
///   - 30 günlük değişim: dönemdeki ilk kayıttan güncel fiyata. Aralık: dönemin kayıtları + güncel fiyat.
///   - Aralıktaki konum: (fiyat − en düşük) / (en yüksek − en düşük); alt / orta / üst üçte bir.
///   - Hareketli ortalama: bugünden ÖNCEKİ günlerin günlük kapanışları (her günün son kaydı), son N tanesinin ortalaması.
/// </summary>
public static class GorunumKartiHesaplayici
{
    public const int DonemGunSayisi = 30;
    public const int KisaOrtalama = 20;
    public const int UzunOrtalama = 50;

    /// <summary>
    /// Kart için okunması gereken geçmiş (takvim günü): 50 iş günü ≈ 70 takvim günü, tatiller için pay bırakılır.
    /// </summary>
    public const int GerekenGecmisGunu = 90;

    public static GorunumKarti Hesapla(Varlik varlik, decimal guncelFiyat, IReadOnlyList<FiyatKaydi> gecmis, SirketVerisi? sirket,
        DateTime simdiUtc)
    {
        bool analistVar = varlik.Piyasa == Piyasa.ABD;
        string yok = SirketVerisi.DesteklenmiyorNedeni;

        UcSonucu<AnalistOzeti> analist;
        UcSonucu<FiyatHedefiOzeti> hedef;
        if (!analistVar)
        {
            analist = UcSonucu<AnalistOzeti>.Alinamadi(yok);
            hedef = UcSonucu<FiyatHedefiOzeti>.Alinamadi(yok);
        }
        else if (sirket is null)
        {
            analist = UcSonucu<AnalistOzeti>.Alinamadi("şirket verisi alınamadı");
            hedef = UcSonucu<FiyatHedefiOzeti>.Alinamadi("şirket verisi alınamadı");
        }
        else
        {
            analist = sirket.Analist.Veri is { } a
                ? AnalistiYorumla(a) is { } oz ? UcSonucu<AnalistOzeti>.Tamam(oz) : UcSonucu<AnalistOzeti>.Alinamadi("analist sayısı sıfır")
                : UcSonucu<AnalistOzeti>.Alinamadi(sirket.Analist.Hata ?? "bilinmeyen neden");
            hedef = sirket.FiyatHedefi.Veri is { } h
                ? UcSonucu<FiyatHedefiOzeti>.Tamam(HedefFarki(h, guncelFiyat))
                : UcSonucu<FiyatHedefiOzeti>.Alinamadi(sirket.FiyatHedefi.Hata ?? "bilinmeyen neden");
        }

        return new GorunumKarti(varlik.Sembol, varlik.Ad, varlik.Piyasa, varlik.ParaBirimi, guncelFiyat, simdiUtc, analistVar,
            analist, hedef, TeknikHesapla(gecmis, guncelFiyat, simdiUtc));
    }

    /// <summary>Al/tut/sat sayılarından eğilim ve oranlar. Toplam sıfırsa null.</summary>
    public static AnalistOzeti? AnalistiYorumla(AnalistGorunumu g)
    {
        int al = g.GucluAl + g.Al;
        int sat = g.Sat + g.GucluSat;
        int toplam = g.Toplam;
        if (toplam <= 0)
            return null;

        var egilim = al * 2 > toplam ? AnalistEgilimi.Olumlu
            : sat * 2 > toplam ? AnalistEgilimi.Olumsuz
            : AnalistEgilimi.Karisik;
        return new AnalistOzeti(egilim, al, g.Tut, sat, Yuzde(al, toplam), Yuzde(g.Tut, toplam), Yuzde(sat, toplam), g);
    }

    public static FiyatHedefiOzeti HedefFarki(FiyatHedefi h, decimal guncelFiyat) =>
        new(h.Ortalama, guncelFiyat, guncelFiyat == 0 ? 0 : Yuzde(h.Ortalama - guncelFiyat, guncelFiyat), h);

    public static TeknikGorunum TeknikHesapla(IReadOnlyList<FiyatKaydi> gecmis, decimal guncelFiyat, DateTime simdiUtc)
    {
        var donem = DonemHesapla(gecmis, guncelFiyat, simdiUtc);

        decimal? konum = null;
        var konumAdi = AraliktakiKonum.Belirsiz;
        if (donem is { } d && d.EnYuksek > d.EnDusuk)
        {
            // Üçte bir, yuvarlanmamış değere göre seçilir; ekranda gösterilen yüzde tam sayıya yuvarlanır (62,5 → 63).
            decimal ham = (guncelFiyat - d.EnDusuk) / (d.EnYuksek - d.EnDusuk) * 100m;
            konum = Math.Round(ham, 0, MidpointRounding.AwayFromZero);
            konumAdi = ham < 100m / 3 ? AraliktakiKonum.AltUcteBir
                : ham <= 200m / 3 ? AraliktakiKonum.OrtaUcteBir
                : AraliktakiKonum.UstUcteBir;
        }

        var kapanislar = GunlukKapanislar(gecmis, simdiUtc);
        return new TeknikGorunum(donem, konum, konumAdi,
            Ortalama(kapanislar, KisaOrtalama, guncelFiyat),
            Ortalama(kapanislar, UzunOrtalama, guncelFiyat));
    }

    /// <summary>
    /// Son <paramref name="gunSayisi"/> takvim gününün değişimi (ilk kayıttan güncel fiyata) ve aralığı
    /// (kayıtlar + güncel fiyat). Dönemde kayıt yoksa null. VarlikOzetiUreticisi de aynı hesabı kullanır.
    /// </summary>
    public static DonemOzeti? DonemHesapla(IEnumerable<FiyatKaydi> gecmis, decimal guncelFiyat, DateTime simdiUtc,
        int gunSayisi = DonemGunSayisi)
    {
        var kayitlar = gecmis
            .Where(k => k.Zaman >= simdiUtc.AddDays(-gunSayisi) && k.Zaman <= simdiUtc)
            .OrderBy(k => k.Zaman)
            .ToList();
        if (kayitlar.Count == 0)
            return null;

        var ilk = kayitlar[0];
        var fiyatlar = kayitlar.Select(k => k.Fiyat).Append(guncelFiyat).ToList();
        return new DonemOzeti(gunSayisi, ilk.Zaman, ilk.Fiyat, Degisim(ilk.Fiyat, guncelFiyat),
            fiyatlar.Min(), fiyatlar.Max(), kayitlar.Count);
    }

    /// <summary>
    /// Bugünden önceki her günün kapanışı = o günün en son kaydı (günlük ya da dakikalık), eskiden yeniye.
    /// Bugün henüz kapanmadığı için sayılmaz.
    /// </summary>
    public static IReadOnlyList<decimal> GunlukKapanislar(IEnumerable<FiyatKaydi> gecmis, DateTime simdiUtc) =>
        gecmis
            .Where(k => k.Zaman < simdiUtc.Date)
            .GroupBy(k => k.Zaman.Date)
            .OrderBy(g => g.Key)
            .Select(g => g.MaxBy(k => k.Zaman)!.Fiyat)
            .ToList();

    private static HareketliOrtalama Ortalama(IReadOnlyList<decimal> kapanislar, int gun, decimal guncelFiyat)
    {
        if (kapanislar.Count < gun)
            return new HareketliOrtalama(gun, null, kapanislar.Count, null);

        decimal ortalama = Math.Round(kapanislar.TakeLast(gun).Average(), 4);
        return new HareketliOrtalama(gun, ortalama, kapanislar.Count, Degisim(ortalama, guncelFiyat));
    }

    private static decimal Degisim(decimal eski, decimal yeni) => eski == 0 ? 0 : Math.Round((yeni - eski) / eski * 100m, 1);

    private static decimal Yuzde(decimal pay, decimal payda) => payda == 0 ? 0 : Math.Round(pay / payda * 100m, 1);
}
