using System.Text;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;
using static PortfolioSim.Business.YapayZeka.OzetBicimi;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Tek bir varlık için asistana gidecek kısa METİN özeti üretir ("AAPL alayım mı?" gibi sorular için):
///   - güncel fiyat ve günlük değişim,
///   - FiyatGecmisi'nden son 30 günün değişimi ve en düşük/en yüksek değeri,
///   - kullanıcının o varlıktaki pozisyonu (yoksa "pozisyon yok") ve o varlıktaki bekleyen emirler,
///   - portföy etkisi: belirtilen adet alınırsa tahmini maliyet, nakdin yetip yetmediği, alım sonrası ağırlık.
///
/// PortfoyOzetiUreticisi ile aynı düzen: Hesapla (saf hesap, test edilebilir) → MetneCevir (modelin okuyacağı metin).
/// Model hiçbir hesap yapmaz; ham fiyat serisi gönderilmez, yalnızca hazır sayılar gider.
/// </summary>
public class VarlikOzetiUreticisi
{
    /// <summary>Özetin ilk satırının başı; asistan ve çevrimdışı yedek özetin eklendiğini bununla anlar.</summary>
    public const string Baslik = "VARLIK ÖZETİ";

    /// <summary>Dönemsel değişim ve aralık için bakılan takvim günü sayısı.</summary>
    public const int DonemGunSayisi = 30;

    private readonly PortfoyHesaplayici _hesaplayici;
    private readonly IFiyatSaglayici _fiyatlar;
    private readonly IKurServisi _kur;
    private readonly decimal _komisyonOrani;

    /// <param name="komisyonOrani">Emir motorunun oranı (0.001 = binde 1); tahmini maliyet aynı oranla hesaplanır.</param>
    public VarlikOzetiUreticisi(PortfoyHesaplayici hesaplayici, IFiyatSaglayici fiyatlar, IKurServisi kur, decimal komisyonOrani)
    {
        _hesaplayici = hesaplayici;
        _fiyatlar = fiyatlar;
        _kur = kur;
        _komisyonOrani = komisyonOrani;
    }

    /// <summary>Veritabanından hesabı, emirleri ve varlığın fiyat geçmişini okuyup özet metnini üretir.</summary>
    /// <param name="adet">Kullanıcının yazdığı adet ("10 adet AAPL"); null ise 1 adet için hesaplanır.</param>
    public async Task<string> UretAsync(PortfoySimOturumu oturum, int hesapId, string sembol, decimal? adet, DateTime? simdiUtc = null)
    {
        DateTime simdi = simdiUtc ?? DateTime.UtcNow;
        var varlik = oturum.Varliklar.SembolIleGetir(sembol);
        var hesap = oturum.Hesaplar.Getir(hesapId);
        var emirler = oturum.Emirler.HesabinEmirleri(hesapId);
        var gecmis = oturum.FiyatGecmisi.VarlikGecmisi(varlik.Id, simdi, DonemGunSayisi);
        return MetneCevir(await HesaplaAsync(varlik, hesap, emirler, gecmis, adet, simdi), simdi);
    }

    /// <summary>Güncel fiyatı ve portföy değerini alıp sayıları hesaplar.</summary>
    public async Task<VarlikBaglami> HesaplaAsync(Varlik varlik, Hesap hesap, IEnumerable<Emir> emirler,
        IReadOnlyList<FiyatKaydi> gecmis, decimal? adet, DateTime simdiUtc)
    {
        decimal fiyat = await _fiyatlar.GuncelFiyatAlAsync(varlik);
        var portfoy = await _hesaplayici.HesaplaAsync(hesap);
        return Hesapla(varlik, fiyat, hesap, portfoy, emirler, gecmis, adet, simdiUtc, _kur, _komisyonOrani);
    }

    /// <summary>Saf hesap (ağ/veritabanı yok): verilen değerlerden değişimleri, pozisyonu ve alım etkisini çıkarır.</summary>
    /// <param name="gecmis">Varlığın fiyat kayıtları (sıra önemli değil); dönem dışındakiler yok sayılır.</param>
    public static VarlikBaglami Hesapla(Varlik varlik, decimal guncelFiyat, Hesap hesap, PortfoyOzeti portfoy,
        IEnumerable<Emir> emirler, IReadOnlyList<FiyatKaydi> gecmis, decimal? adet, DateTime simdiUtc,
        IKurServisi kur, decimal komisyonOrani)
    {
        var kayitlar = gecmis
            .Where(k => k.Zaman >= simdiUtc.AddDays(-DonemGunSayisi) && k.Zaman <= simdiUtc)
            .OrderBy(k => k.Zaman)
            .ToList();

        // Günlük değişim: bugünden (UTC gün başı) önceki son kayıt "önceki kapanış" sayılır.
        decimal? oncekiKapanis = kayitlar.LastOrDefault(k => k.Zaman < simdiUtc.Date)?.Fiyat;
        decimal? gunluk = oncekiKapanis is { } ok && ok > 0 ? DegisimYuzdesi(ok, guncelFiyat) : null;

        return new VarlikBaglami(
            varlik.Sembol,
            varlik.Ad,
            varlik.Piyasa,
            varlik.ParaBirimi,
            hesap.ParaBirimi,
            guncelFiyat,
            oncekiKapanis,
            gunluk,
            DonemHesapla(kayitlar, guncelFiyat),
            PozisyonBul(varlik, portfoy),
            BekleyenEmirler(varlik, hesap, emirler, guncelFiyat),
            AlimHesapla(varlik, guncelFiyat, hesap, portfoy, adet, kur, komisyonOrani));
    }

    /// <summary>30 günlük değişim (ilk kayıttan güncel fiyata) ve aralık (kayıtlar + güncel fiyat).</summary>
    private static DonemOzeti? DonemHesapla(List<FiyatKaydi> kayitlar, decimal guncelFiyat)
    {
        if (kayitlar.Count == 0)
            return null;

        var ilk = kayitlar[0];
        var fiyatlar = kayitlar.Select(k => k.Fiyat).Append(guncelFiyat).ToList();
        return new DonemOzeti(DonemGunSayisi, ilk.Zaman, ilk.Fiyat, DegisimYuzdesi(ilk.Fiyat, guncelFiyat),
            fiyatlar.Min(), fiyatlar.Max(), kayitlar.Count);
    }

    private static VarlikPozisyonu? PozisyonBul(Varlik varlik, PortfoyOzeti portfoy)
    {
        var p = portfoy.Pozisyonlar.FirstOrDefault(x => string.Equals(x.Sembol, varlik.Sembol, StringComparison.OrdinalIgnoreCase));
        return p is null
            ? null
            : new VarlikPozisyonu(p.Adet, Para(p.OrtalamaMaliyet), p.GuncelDeger, p.KarZarar, p.KarZararYuzdesi,
                Yuzde(p.GuncelDeger, portfoy.ToplamDeger));
    }

    private static List<BekleyenEmirOzeti> BekleyenEmirler(Varlik varlik, Hesap hesap, IEnumerable<Emir> emirler, decimal guncelFiyat)
    {
        var fiyat = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase) { [varlik.Sembol] = guncelFiyat };
        return emirler
            .Where(e => PortfoyOzetiUreticisi.AyniHesap(hesap, e.HesapId, e.Hesap)
                        && e.Durum == EmirDurumu.Bekliyor
                        && string.Equals(e.Varlik.Sembol, varlik.Sembol, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.OlusturmaZamani)
            .Select(e => PortfoyOzetiUreticisi.BekleyenEmir(e, fiyat))
            .ToList();
    }

    /// <summary>
    /// Piyasa emriyle güncel fiyattan alım: tutar = adet × fiyat (hesap para birimine çevrilmiş), komisyon emir
    /// motoruyla aynı (tutar × oran). Alım sonrası ağırlık = (mevcut pozisyon + alınan) / (toplam değer − komisyon).
    /// </summary>
    private static AlimEtkisi AlimHesapla(Varlik varlik, decimal fiyat, Hesap hesap, PortfoyOzeti portfoy,
        decimal? istenenAdet, IKurServisi kur, decimal komisyonOrani)
    {
        decimal adet = istenenAdet is > 0 ? istenenAdet.Value : 1m;
        decimal? kurOrani = varlik.ParaBirimi == hesap.ParaBirimi ? null : kur.Cevir(1m, varlik.ParaBirimi, hesap.ParaBirimi);
        decimal birim = fiyat * (kurOrani ?? 1m);

        decimal tutar = Para(adet * birim);
        decimal komisyon = Para(tutar * komisyonOrani);
        decimal toplam = tutar + komisyon;
        decimal nakit = portfoy.Nakit;
        bool yeterli = nakit >= toplam;

        decimal mevcut = portfoy.Pozisyonlar
            .Where(p => string.Equals(p.Sembol, varlik.Sembol, StringComparison.OrdinalIgnoreCase))
            .Sum(p => p.GuncelDeger);
        decimal? agirlik = yeterli ? Yuzde(mevcut + tutar, portfoy.ToplamDeger - komisyon) : null;

        decimal birimMaliyet = birim * (1 + komisyonOrani);
        decimal enFazla = birimMaliyet > 0 ? Math.Floor(nakit / birimMaliyet) : 0;

        return new AlimEtkisi(adet, istenenAdet is > 0, kurOrani is { } k ? Math.Round(k, 4) : null,
            tutar, komisyon, toplam, nakit, yeterli, agirlik, Math.Max(0, enFazla));
    }

    private static decimal DegisimYuzdesi(decimal eski, decimal yeni) => eski == 0 ? 0 : Math.Round((yeni - eski) / eski * 100m, 1);

    // ================= Metin =================

    /// <summary>Modelin okuyacağı kısa metin. Ham fiyat serisi yok; yalnızca hazır sayılar.</summary>
    public static string MetneCevir(VarlikBaglami b, DateTime simdiUtc)
    {
        var fpb = b.FiyatParaBirimi;
        string hpb = b.HesapParaBirimi.ToString();
        var s = new StringBuilder();

        s.AppendLine($"{Baslik}: {b.Sembol} — {b.Ad} ({PiyasaAdi(b.Piyasa)}, fiyat {fpb}, hesap para birimi {hpb}, " +
                     $"{TarihSaat(simdiUtc.ToLocalTime())})");

        string gunluk = b.GunlukDegisimYuzdesi is { } g
            ? $"{YuzdeMetni(g, isaretli: true)} (önceki kapanış {BirimFiyat(b.OncekiKapanis!.Value, fpb)})"
            : "bilinmiyor (önceki güne ait fiyat kaydı yok)";
        s.AppendLine($"Güncel fiyat: {BirimFiyat(b.GuncelFiyat, fpb)} | Günlük değişim: {gunluk}");

        s.AppendLine(b.Donem is { } d
            ? $"Son {d.GunSayisi} gün (uygulamanın fiyat geçmişi, ilk kayıt {Tarih(d.IlkKayitZamani.ToLocalTime())}, {d.KayitSayisi} kayıt): " +
              $"değişim {YuzdeMetni(d.DegisimYuzdesi, isaretli: true)} (ilk fiyat {BirimFiyat(d.IlkFiyat, fpb)}) | " +
              $"en düşük {BirimFiyat(d.EnDusuk, fpb)} | en yüksek {BirimFiyat(d.EnYuksek, fpb)}"
            : $"Son {DonemGunSayisi} gün: fiyat geçmişi yok, dönemsel değişim ve aralık hesaplanamadı.");

        s.AppendLine(b.Pozisyon is { } p
            ? $"Pozisyon: {Sayi(p.Adet)} adet | ort. maliyet {Tutar(p.OrtalamaMaliyet, hpb)} | değer {Tutar(p.GuncelDeger, hpb)} | " +
              $"K/Z {Isaretli(p.KarZarar, hpb)} ({YuzdeMetni(p.KarZararYuzdesi, isaretli: true)}) | portföydeki ağırlık {YuzdeMetni(p.Agirlik)}"
            : "Pozisyon: yok (kullanıcının bu varlıkta pozisyonu bulunmuyor).");

        if (b.BekleyenEmirler.Count == 0)
        {
            s.AppendLine("Bu varlıkta bekleyen emir: yok.");
        }
        else
        {
            s.AppendLine($"Bu varlıkta bekleyen emirler ({b.BekleyenEmirler.Count}):");
            foreach (var e in b.BekleyenEmirler)
            {
                string seviye = e.Seviye is { } sv ? $", seviye {BirimFiyat(sv, e.ParaBirimi)}" : "";
                string uzaklik = e.UzaklikYuzdesi is { } u ? $" (güncel fiyata uzaklık {YuzdeMetni(u, isaretli: true)})" : "";
                s.AppendLine($"- {e.Tur} {YonAdi(e.Yon)} {Sayi(e.Adet)} adet{seviye}{uzaklik}");
            }
        }

        var a = b.Alim;
        string kapsam = a.AdetBelirtildi ? $"{Sayi(a.Adet)} adet" : "adet belirtilmedi, 1 adet için";
        string kur = a.Kur is { } k ? $", kur 1 {fpb} = {k.ToString("#,0.####", Tr)} {hpb}" : "";
        string yeterlilik = a.NakitYeterli
            ? $"nakit yeterli | alım sonrası bu varlığın portföydeki ağırlığı {YuzdeMetni(a.AlimSonrasiAgirlik!.Value)}"
            : $"nakit YETERSİZ (eksik {Tutar(a.ToplamMaliyet - a.Nakit, hpb)})";
        s.Append($"Alım etkisi ({kapsam}, güncel fiyattan piyasa emri, tahmini{kur}): tutar {Tutar(a.Tutar, hpb)} + komisyon " +
                 $"{Tutar(a.Komisyon, hpb)} = {Tutar(a.ToplamMaliyet, hpb)} | mevcut nakit {Tutar(a.Nakit, hpb)} → {yeterlilik} | " +
                 $"mevcut nakitle alınabilecek en fazla {Sayi(a.AlinabilecekEnFazlaAdet)} adet");

        return s.ToString();
    }
}
