using System.Text;
using Lidya.Business.Fiyat;
using Lidya.Business.Portfoy;
using Lidya.Business.Servisler;
using Lidya.Domain.Emirler;
using Lidya.Domain.Enums;
using Lidya.Domain.Modeller;
using static Lidya.Business.YapayZeka.OzetBicimi;

namespace Lidya.Business.YapayZeka;

/// <summary>
/// Aktif simülasyonun durumunu asistan için kısa bir METİN özetine çevirir:
/// hesap, nakit, toplam değer ve kâr/zarar; pozisyonlar (ağırlık dahil); piyasa dağılımı; yoğunlaşma;
/// bekleyen emirler; son 5 işlem.
///
/// Kurallar:
///   - Yalnızca İSTENEN hesabın verisi kullanılır; başka hesabın emri/işlemi listeye karışsa bile süzülür.
///   - Bütün hesaplar burada yapılır; modele hazır sayı verilir, ham fiyat serisi gönderilmez (token tasarrufu).
///   - İki adım: Hesapla (sayılar, test edilebilir) → MetneCevir (modelin okuyacağı metin).
/// </summary>
public class PortfoyOzetiUreticisi
{
    /// <summary>Özetin ilk satırı; asistan ve çevrimdışı yedek özetin eklendiğini bununla anlar.</summary>
    public const string Baslik = "PORTFÖY ÖZETİ";

    public const int SonIslemSayisi = 5;


    private readonly PortfoyHesaplayici _hesaplayici;
    private readonly IFiyatSaglayici _fiyatlar;

    public PortfoyOzetiUreticisi(PortfoyHesaplayici hesaplayici, IFiyatSaglayici fiyatlar)
    {
        _hesaplayici = hesaplayici;
        _fiyatlar = fiyatlar;
    }

    /// <summary>Veritabanından aktif hesabı, onun emirlerini ve işlemlerini okuyup özet metnini üretir.</summary>
    public async Task<string> UretAsync(LidyaOturumu oturum, int hesapId)
    {
        var hesap = oturum.Hesaplar.Getir(hesapId);
        var bekleyenler = oturum.Emirler.HesabinEmirleri(hesapId).Where(e => e.Durum == EmirDurumu.Bekliyor);
        var islemler = oturum.Islemler.HesabinIslemleri(hesapId);
        return MetneCevir(await HesaplaAsync(hesap, bekleyenler, islemler));
    }

    /// <summary>
    /// Risk sorusu için: portföy özeti metni + risk dağılımı. İkisi de TEK bir PortfoyOzeti'nden hesaplanır; fiyatlar
    /// arada değişse bile modele giden metindeki yüzdeler ile grafikteki yüzdeler birebir aynı kalır.
    /// </summary>
    public async Task<PortfoyRiskDegerlendirmesi> RiskIleUretAsync(LidyaOturumu oturum, int hesapId)
    {
        var hesap = oturum.Hesaplar.Getir(hesapId);
        var bekleyenler = oturum.Emirler.HesabinEmirleri(hesapId).Where(e => e.Durum == EmirDurumu.Bekliyor);
        var islemler = oturum.Islemler.HesabinIslemleri(hesapId);
        var ozet = await _hesaplayici.HesaplaAsync(hesap);
        var baglam = await HesaplaAsync(hesap, ozet, bekleyenler, islemler);
        return RiskIleMetneCevir(baglam, RiskDagilimiHesaplayici.Hesapla(ozet));
    }

    /// <summary>Portföy özeti metninin sonuna risk bölümünü ekler.</summary>
    public static PortfoyRiskDegerlendirmesi RiskIleMetneCevir(PortfoyBaglami baglam, RiskDagilimi risk) =>
        new(MetneCevir(baglam) + Environment.NewLine + Environment.NewLine + RiskDagilimiMetni.MetneCevir(risk), risk);

    /// <summary>Güncel fiyatları alıp sayıları hesaplar.</summary>
    public async Task<PortfoyBaglami> HesaplaAsync(Hesap hesap, IEnumerable<Emir> emirler, IEnumerable<Islem> islemler) =>
        await HesaplaAsync(hesap, await _hesaplayici.HesaplaAsync(hesap), emirler, islemler);

    /// <summary>Önceden hesaplanmış portföy değeriyle bekleyen emirlerin fiyatlarını alıp sayıları hesaplar.</summary>
    private async Task<PortfoyBaglami> HesaplaAsync(Hesap hesap, PortfoyOzeti ozet, IEnumerable<Emir> emirler, IEnumerable<Islem> islemler)
    {

        // Bekleyen emirlerin seviyeye uzaklığı için güncel fiyat (portföyde olmayan varlıklar da olabilir).
        var bekleyenler = emirler.Where(e => AyniHesap(hesap, e.HesapId, e.Hesap) && e.Durum == EmirDurumu.Bekliyor).ToList();
        var fiyatlar = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var varlik in bekleyenler.Select(e => e.Varlik).DistinctBy(v => v.Sembol))
        {
            try
            {
                fiyatlar[varlik.Sembol] = await _fiyatlar.GuncelFiyatAlAsync(varlik);
            }
            catch (Exception)
            {
                // Fiyat alınamazsa uzaklık "bilinmiyor" yazılır; özet yine üretilir.
            }
        }

        return Hesapla(hesap, ozet, bekleyenler, islemler, fiyatlar);
    }

    /// <summary>Saf hesap: verilen değerlerden yüzdeleri, dağılımı ve yoğunlaşmayı çıkarır (ağ/veritabanı yok).</summary>
    /// <param name="fiyatlar">Bekleyen emirlerin varlıklarının güncel fiyatı (sembol → fiyat); eksikse uzaklık null.</param>
    public static PortfoyBaglami Hesapla(Hesap hesap, PortfoyOzeti ozet, IEnumerable<Emir> emirler, IEnumerable<Islem> islemler,
        IReadOnlyDictionary<string, decimal> fiyatlar)
    {
        decimal toplam = ozet.ToplamDeger;
        var piyasalar = hesap.Pozisyonlar.ToDictionary(p => p.Varlik.Sembol, p => p.Varlik.Piyasa, StringComparer.OrdinalIgnoreCase);

        var pozisyonlar = ozet.Pozisyonlar
            .Select(p => new PozisyonOzeti(
                p.Sembol,
                piyasalar.GetValueOrDefault(p.Sembol),
                p.Adet,
                Para(p.OrtalamaMaliyet),
                p.GuncelFiyat,
                p.FiyatParaBirimi,
                p.GuncelDeger,
                p.KarZarar,
                p.KarZararYuzdesi,
                Yuzde(p.GuncelDeger, toplam)))
            .OrderByDescending(p => p.GuncelDeger)
            .ToList();

        // Her piyasa için (pozisyonu olmasa da) toplam değerdeki pay.
        var dagilim = Enum.GetValues<Piyasa>().ToDictionary(
            piyasa => piyasa,
            piyasa => Yuzde(pozisyonlar.Where(p => p.Piyasa == piyasa).Sum(p => p.GuncelDeger), toplam));

        var bekleyenler = emirler
            .Where(e => AyniHesap(hesap, e.HesapId, e.Hesap) && e.Durum == EmirDurumu.Bekliyor)
            .OrderBy(e => e.OlusturmaZamani)
            .Select(e => BekleyenEmir(e, fiyatlar))
            .ToList();

        var sonIslemler = islemler
            .Where(i => AyniHesap(hesap, i.HesapId, i.Hesap))
            .OrderByDescending(i => i.Zaman)
            .Take(SonIslemSayisi)
            .Select(i => new SonIslemOzeti(i.Zaman.ToLocalTime(), i.Varlik.Sembol, i.Yon, i.Adet, i.Fiyat, i.Varlik.ParaBirimi))
            .ToList();

        return new PortfoyBaglami(
            hesap.Ad,
            hesap.ParaBirimi,
            ozet.Nakit,
            Yuzde(ozet.Nakit, toplam),
            ozet.ToplamPozisyonDegeri,
            toplam,
            ozet.ToplamMaliyet,
            ozet.ToplamKarZarar,
            Yuzde(ozet.ToplamKarZarar, ozet.ToplamMaliyet),
            pozisyonlar,
            dagilim,
            pozisyonlar.FirstOrDefault(),
            bekleyenler,
            sonIslemler);
    }

    internal static BekleyenEmirOzeti BekleyenEmir(Emir emir, IReadOnlyDictionary<string, decimal> fiyatlar)
    {
        (string tur, decimal? seviye) = emir switch
        {
            LimitEmri l => ("Limit", (decimal?)l.LimitFiyati),
            StopEmri s => ("Stop", s.StopFiyati),
            _ => ("Piyasa", null),
        };
        decimal? fiyat = fiyatlar.TryGetValue(emir.Varlik.Sembol, out var f) ? f : null;
        decimal? uzaklik = seviye is { } sv && fiyat is { } gf && gf != 0 ? Math.Round((sv - gf) / gf * 100m, 1) : null;
        return new BekleyenEmirOzeti(tur, emir.Varlik.Sembol, emir.Yon, emir.Adet, seviye, emir.Varlik.ParaBirimi, fiyat, uzaklik);
    }

    /// <summary>
    /// Kayıt bu hesaba mı ait? Veritabanından gelen kayıtta Id karşılaştırılır; henüz kaydedilmemiş
    /// (Id = 0) nesnelerde aynı Hesap nesnesi mi diye bakılır. Başka hesabın verisi özete asla girmez.
    /// </summary>
    internal static bool AyniHesap(Hesap hesap, int kayitHesapId, Hesap? kayitHesabi) =>
        hesap.Id != 0 ? kayitHesapId == hesap.Id : ReferenceEquals(kayitHesabi, hesap);

    // ================= Metin =================

    /// <summary>Modelin okuyacağı kısa metin. Ham fiyat serisi yok; yalnızca hazır sayılar.</summary>
    public static string MetneCevir(PortfoyBaglami b)
    {
        string pb = b.ParaBirimi.ToString();
        var s = new StringBuilder();

        s.AppendLine($"{Baslik} (aktif simülasyon: \"{b.HesapAdi}\", hesap para birimi {pb}, {DateTime.Now.ToString("dd.MM.yyyy HH:mm", Tr)})");
        s.AppendLine($"Yüzdeler toplam portföy değerine (nakit dahil) göredir. Tutarlar {pb}; birim fiyat ve emir seviyeleri varlığın kendi para birimindedir.");
        s.AppendLine($"Toplam portföy değeri: {Tutar(b.ToplamDeger, pb)} | Nakit: {Tutar(b.Nakit, pb)} ({YuzdeMetni(b.NakitOrani)}) | " +
                     $"Pozisyonların değeri: {Tutar(b.PozisyonDegeri, pb)} | Toplam maliyet: {Tutar(b.ToplamMaliyet, pb)} | " +
                     $"Toplam kâr/zarar: {Isaretli(b.ToplamKarZarar, pb)} ({YuzdeMetni(b.ToplamKarZararYuzdesi, isaretli: true)})");

        if (b.Pozisyonlar.Count == 0)
        {
            s.AppendLine("Pozisyonlar: yok. Portföyün tamamı nakit.");
        }
        else
        {
            s.AppendLine($"Pozisyonlar ({b.Pozisyonlar.Count}, değere göre büyükten küçüğe):");
            foreach (var p in b.Pozisyonlar)
                s.AppendLine($"- {p.Sembol} ({PiyasaAdi(p.Piyasa)}): {Sayi(p.Adet)} adet | ort. maliyet {Tutar(p.OrtalamaMaliyet, pb)} | " +
                             $"güncel fiyat {Tutar(p.GuncelFiyat, p.FiyatParaBirimi.ToString())} | değer {Tutar(p.GuncelDeger, pb)} | " +
                             $"K/Z {Isaretli(p.KarZarar, pb)} ({YuzdeMetni(p.KarZararYuzdesi, isaretli: true)}) | ağırlık {YuzdeMetni(p.Agirlik)}");
        }

        s.AppendLine("Piyasa dağılımı: " + string.Join(" | ",
            b.PiyasaDagilimi.Select(d => $"{PiyasaAdi(d.Key)} {YuzdeMetni(d.Value)}").Append($"Nakit {YuzdeMetni(b.NakitOrani)}")));

        s.AppendLine(b.EnBuyukPozisyon is { } en
            ? $"Yoğunlaşma: en büyük pozisyon {en.Sembol}, portföydeki payı {YuzdeMetni(en.Agirlik)}."
            : "Yoğunlaşma: pozisyon olmadığı için yok.");

        if (b.BekleyenEmirler.Count == 0)
        {
            s.AppendLine("Bekleyen emirler: yok.");
        }
        else
        {
            s.AppendLine($"Bekleyen emirler ({b.BekleyenEmirler.Count}):");
            foreach (var e in b.BekleyenEmirler)
            {
                string birim = e.ParaBirimi.ToString();
                string seviye = e.Seviye is { } sv ? $", seviye {Tutar(sv, birim)}" : "";
                string durum = e.GuncelFiyat is { } gf
                    ? $" (güncel fiyat {Tutar(gf, birim)}" + (e.UzaklikYuzdesi is { } u ? $", seviyeye uzaklık {YuzdeMetni(u, isaretli: true)})" : ")")
                    : " (güncel fiyat alınamadı)";
                s.AppendLine($"- {e.Tur} {YonAdi(e.Yon)} {e.Sembol} {Sayi(e.Adet)} adet{seviye}{durum}");
            }
        }

        if (b.SonIslemler.Count == 0)
        {
            s.Append("Son işlemler: henüz işlem yok.");
        }
        else
        {
            s.AppendLine($"Son işlemler (en yeni önce, {b.SonIslemler.Count}):");
            s.Append(string.Join(Environment.NewLine, b.SonIslemler.Select(i =>
                $"- {i.Zaman.ToString("dd.MM.yyyy HH:mm", Tr)} | {i.Sembol} | {YonAdi(i.Yon)} | {Sayi(i.Adet)} adet | {Tutar(i.Fiyat, i.ParaBirimi.ToString())}")));
        }

        return s.ToString();
    }
}
