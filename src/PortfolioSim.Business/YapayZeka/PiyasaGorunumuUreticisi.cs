using System.Text;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Gorunum;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Business.Sirket;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;
using static PortfolioSim.Business.YapayZeka.OzetBicimi;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Sembol belirtilmeyen tavsiye soruları için ("ne alayım?", "bir hisse önerir misin?") tüm varlık kataloğunun
/// kısa METİN özeti:
///   - her varlık: sembol, ad, piyasa, güncel fiyat, günlük değişim, son 30 günün değişimi,
///   - bugün en çok yükselen/düşen 3 varlık, son 30 günde en çok yükselen/düşen 3 varlık (FiyatGecmisi'nden),
///   - ABD hisselerinde analist görünümü (Olumlu / Karışık / Olumsuz) ve ham sayılar, kaynak ve tarihiyle,
///   - kullanıcının durumu: nakit oranı ve pozisyonu olan varlıklar.
///
/// Sıralamalar yalnızca yüzde değişime göredir; "yükselen" listesine yalnızca artanlar, "düşen" listesine yalnızca
/// azalanlar girer (hepsi düştüyse "yükselen yok" yazılır, düşen bir varlık yükselen gibi gösterilmez).
/// Veri eksikse o satırda nedeniyle yazılır, hiçbir sayı uydurulmaz: 30 günü kapsamayan geçmiş sıralamaya alınmaz.
///
/// Diğer özetlerle aynı düzen: Hesapla (saf hesap, test edilebilir) → MetneCevir (modelin okuyacağı metin).
/// </summary>
public class PiyasaGorunumuUreticisi
{
    /// <summary>Özetin ilk satırının başı; asistan ve çevrimdışı yedek özetin eklendiğini bununla anlar.</summary>
    public const string Baslik = "PİYASA GÖRÜNÜMÜ";

    /// <summary>Dönemsel değişim için bakılan takvim günü sayısı.</summary>
    public const int DonemGunSayisi = 30;

    /// <summary>
    /// 30 günlük değişim, ilk kayıt en az bu kadar gün önceyse geçerli sayılır (hafta sonu ve tatil boşluğu payı).
    /// Daha kısa geçmiş "veri eksik" yazılır ve sıralamaya alınmaz: 3 günlük değişim 30 günlük gibi gösterilmez.
    /// </summary>
    public const int EnAzKapsamGunu = 25;

    /// <summary>Önceki kapanış bundan eskiyse günlük değişim hesaplanmaz (hafta sonu + bir tatil günü payı).</summary>
    public const int OncekiKapanisEnEskiGun = 4;

    /// <summary>Her sıralamada gösterilen en fazla varlık.</summary>
    public const int SiralamaSayisi = 3;

    public const string AnalistYalnizcaAbd = "kaynak yok (analist verisi yalnızca ABD hisseleri için bağlı)";

    private readonly PortfoyHesaplayici _hesaplayici;
    private readonly IFiyatSaglayici _fiyatlar;
    private readonly ISirketVerisiKaynagi? _sirketVerisi;

    /// <param name="sirketVerisi">ABD hisselerinin analist görünümü (Finnhub); verilmezse "ulaşılamadı" yazılır.</param>
    public PiyasaGorunumuUreticisi(PortfoyHesaplayici hesaplayici, IFiyatSaglayici fiyatlar, ISirketVerisiKaynagi? sirketVerisi = null)
    {
        _hesaplayici = hesaplayici;
        _fiyatlar = fiyatlar;
        _sirketVerisi = sirketVerisi;
    }

    /// <summary>
    /// ABD hisselerinin analist görünümünü sırayla getirir (yalnızca analist ucu, 30 dk önbellekli). Yalnızca ağa çıkar,
    /// veritabanına dokunmaz; arayüz bunu veritabanı kilidini almadan çağırabilir. Kaynak yoksa boş sözlük.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, UcSonucu<AnalistGorunumu>>> AnalistleriGetirAsync(CancellationToken iptal = default)
    {
        var sonuc = new Dictionary<string, UcSonucu<AnalistGorunumu>>(StringComparer.OrdinalIgnoreCase);
        if (_sirketVerisi is null)
            return sonuc;
        foreach (var varlik in VarlikKatalogu.Olustur().Where(v => v.Piyasa == Piyasa.ABD))
            sonuc[varlik.Sembol] = await _sirketVerisi.AnalistGetirAsync(varlik, iptal);
        return sonuc;
    }

    /// <summary>Veritabanından varlıkları, fiyat geçmişini ve (varsa) aktif hesabı okuyup özet metnini üretir.</summary>
    /// <param name="hesapId">Aktif simülasyon; null ise kullanıcı durumu "aktif simülasyon yok" yazılır.</param>
    /// <param name="analistler">Önceden alınmış analist sonuçları (bkz. AnalistleriGetirAsync).</param>
    public async Task<string> UretAsync(PortfoySimOturumu oturum, int? hesapId,
        IReadOnlyDictionary<string, UcSonucu<AnalistGorunumu>> analistler, DateTime? simdiUtc = null)
    {
        DateTime simdi = simdiUtc ?? DateTime.UtcNow;
        var girdiler = new List<PiyasaGirdisi>();
        foreach (var varlik in oturum.Varliklar.Listele())
        {
            decimal? fiyat;
            try
            {
                fiyat = await _fiyatlar.GuncelFiyatAlAsync(varlik);
            }
            catch (Exception)
            {
                fiyat = null;   // satırda "güncel fiyat alınamadı" yazılır; diğer varlıklar etkilenmez
            }
            girdiler.Add(new PiyasaGirdisi(varlik, fiyat, oturum.FiyatGecmisi.VarlikGecmisi(varlik.Id, simdi, DonemGunSayisi),
                analistler.GetValueOrDefault(varlik.Sembol)));
        }

        PortfoyOzeti? portfoy = null;
        string? hesapAdi = null;
        string? kullaniciEksik = null;
        if (hesapId is not { } id)
        {
            kullaniciEksik = "aktif simülasyon yok";
        }
        else
        {
            try
            {
                var hesap = oturum.Hesaplar.Getir(id);
                hesapAdi = hesap.Ad;
                portfoy = await _hesaplayici.HesaplaAsync(hesap);
            }
            catch (Exception ex)
            {
                kullaniciEksik = $"portföy okunamadı ({ex.Message})";
            }
        }

        return MetneCevir(Hesapla(girdiler, portfoy, hesapAdi, simdi, kullaniciEksik));
    }

    // ================= Hesap =================

    /// <summary>Saf hesap (ağ/veritabanı yok): değişimleri, sıralamaları ve kullanıcı durumunu çıkarır.</summary>
    /// <param name="portfoy">Aktif hesabın özeti; null ise kullanıcı durumu eksik yazılır.</param>
    /// <param name="kullaniciEksik">Portföy yoksa nedeni (verilmezse "aktif simülasyon yok").</param>
    public static PiyasaBaglami Hesapla(IEnumerable<PiyasaGirdisi> girdiler, PortfoyOzeti? portfoy, string? hesapAdi,
        DateTime simdiUtc, string? kullaniciEksik = null)
    {
        var varliklar = girdiler
            .Select(g => VarlikHesapla(g, simdiUtc))
            .OrderBy(v => v.Piyasa).ThenBy(v => v.Sembol)
            .ToList();

        var gunluk = varliklar
            .Where(v => v.GunlukDegisimYuzdesi is not null)
            .Select(v => new PiyasaHareketi(v.Sembol, v.GunlukDegisimYuzdesi!.Value))
            .ToList();
        var donem = varliklar
            .Where(v => v.Donem is not null)
            .Select(v => new PiyasaHareketi(v.Sembol, v.Donem!.DegisimYuzdesi))
            .ToList();

        KullaniciDurumu? kullanici = portfoy is null ? null : new KullaniciDurumu(
            hesapAdi ?? "",
            portfoy.ParaBirimi,
            Yuzde(portfoy.Nakit, portfoy.ToplamDeger),
            portfoy.Pozisyonlar
                .Select(p => new PozisyonPayi(p.Sembol, Yuzde(p.GuncelDeger, portfoy.ToplamDeger)))
                .OrderByDescending(p => p.Agirlik)
                .ToList());

        return new PiyasaBaglami(simdiUtc, varliklar,
            Yukselenler(gunluk), Dusenler(gunluk), Yukselenler(donem), Dusenler(donem),
            kullanici, kullanici is null ? kullaniciEksik ?? "aktif simülasyon yok" : null);
    }

    private static List<PiyasaHareketi> Yukselenler(IEnumerable<PiyasaHareketi> h) =>
        h.Where(x => x.DegisimYuzdesi > 0).OrderByDescending(x => x.DegisimYuzdesi).ThenBy(x => x.Sembol).Take(SiralamaSayisi).ToList();

    private static List<PiyasaHareketi> Dusenler(IEnumerable<PiyasaHareketi> h) =>
        h.Where(x => x.DegisimYuzdesi < 0).OrderBy(x => x.DegisimYuzdesi).ThenBy(x => x.Sembol).Take(SiralamaSayisi).ToList();

    private static PiyasaVarligi VarlikHesapla(PiyasaGirdisi g, DateTime simdiUtc)
    {
        var v = g.Varlik;
        var kayitlar = g.Gecmis
            .Where(k => k.Zaman >= simdiUtc.AddDays(-DonemGunSayisi) && k.Zaman <= simdiUtc)
            .OrderBy(k => k.Zaman)
            .ToList();

        // ---- Günlük: bugünden (UTC gün başı) önceki son kayıt "önceki kapanış" (VarlikOzetiUreticisi ile aynı kural) ----
        decimal? gunluk = null;
        string? gunlukEksik = null;
        var onceki = kayitlar.LastOrDefault(k => k.Zaman < simdiUtc.Date);
        if (g.GuncelFiyat is not { } fiyat)
            gunlukEksik = "güncel fiyat alınamadı";
        else if (onceki is null || onceki.Fiyat <= 0)
            gunlukEksik = "önceki güne ait fiyat kaydı yok";
        else if (onceki.Zaman < simdiUtc.Date.AddDays(-OncekiKapanisEnEskiGun))
            gunlukEksik = $"son kayıt {Tarih(onceki.Zaman.ToLocalTime())} tarihli, önceki kapanış bilinmiyor";
        else
            gunluk = Math.Round((fiyat - onceki.Fiyat) / onceki.Fiyat * 100m, 1);

        // ---- 30 gün: geçmiş en az EnAzKapsamGunu günü kapsamalı ----
        DonemOzeti? donem = null;
        string? donemEksik = null;
        if (g.GuncelFiyat is not { } f)
        {
            donemEksik = "güncel fiyat alınamadı";
        }
        else if (GorunumKartiHesaplayici.DonemHesapla(kayitlar, f, simdiUtc, DonemGunSayisi) is not { } d)
        {
            donemEksik = "uygulamada fiyat geçmişi yok";
        }
        else if (d.IlkKayitZamani > simdiUtc.AddDays(-EnAzKapsamGunu))
        {
            donemEksik = $"geçmiş yalnızca {Tarih(d.IlkKayitZamani.ToLocalTime())} tarihinden başlıyor, 30 günü kapsamıyor";
        }
        else
        {
            donem = d;
        }

        // ---- Analist: yalnızca ABD hisseleri ----
        AnalistOzeti? analist = null;
        string? analistEksik = null;
        if (v.Piyasa != Piyasa.ABD)
            analistEksik = AnalistYalnizcaAbd;
        else if (g.Analist is null)
            analistEksik = "bu veriye ulaşılamadı (şirket verisi kaynağı yok)";
        else if (g.Analist.Veri is not { } ham)
            analistEksik = g.Analist.PlandaKapali
                ? FinnhubSirketVerisiKaynagi.PlandaKapaliMetni
                : $"bu veriye ulaşılamadı ({g.Analist.Hata})";
        else if (GorunumKartiHesaplayici.AnalistiYorumla(ham) is not { } a)
            analistEksik = "kaynakta bu dönem için analist sayısı yok";
        else
            analist = a;

        return new PiyasaVarligi(v.Sembol, v.Ad, v.Piyasa, v.ParaBirimi, g.GuncelFiyat, gunluk, gunlukEksik,
            donem, donemEksik, analist, analistEksik);
    }

    // ================= Metin =================

    public static string EgilimMetni(AnalistEgilimi e) => e switch
    {
        AnalistEgilimi.Olumlu => "Olumlu",
        AnalistEgilimi.Olumsuz => "Olumsuz",
        _ => "Karışık",
    };

    /// <summary>Modelin okuyacağı kompakt metin. Ham fiyat serisi yok; yalnızca hazır sayılar.</summary>
    public static string MetneCevir(PiyasaBaglami b)
    {
        var s = new StringBuilder();
        s.AppendLine($"{Baslik} ({TarihSaat(b.ZamanUtc.ToLocalTime())}, {b.Varliklar.Count} varlık; bütün sayıları uygulama hesapladı)");
        s.AppendLine("Fiyatlar varlığın kendi para birimindedir. \"Bugün\" önceki kapanışa göre, \"30 gün\" uygulamanın fiyat " +
                     "geçmişindeki 30 gün önceki ilk kayda göre değişimdir. Sıralamalar yalnızca yüzde değişime göredir; öneri değildir.");

        s.AppendLine("Varlıklar:");
        foreach (var v in b.Varliklar)
        {
            string fiyat = v.GuncelFiyat is { } f ? BirimFiyat(f, v.ParaBirimi) : "güncel fiyat alınamadı";
            string bugun = v.GunlukDegisimYuzdesi is { } g ? YuzdeMetni(g, isaretli: true) : $"veri yok ({v.GunlukEksik})";
            string donem = v.Donem is { } d ? YuzdeMetni(d.DegisimYuzdesi, isaretli: true) : $"veri eksik ({v.DonemEksik})";
            string satir = $"- {v.Sembol} ({v.Ad}, {PiyasaAdi(v.Piyasa)}): {fiyat} | bugün {bugun} | 30 gün {donem}";
            if (v.Piyasa == Piyasa.ABD)
                satir += " | analist: " + AnalistMetni(v);
            s.AppendLine(satir);
        }

        s.AppendLine($"Bugün en çok yükselen: {Siralama(b.BugunYukselenler, "bugün yükselen varlık yok", b.Varliklar.Any(v => v.GunlukDegisimYuzdesi is not null))}");
        s.AppendLine($"Bugün en çok düşen: {Siralama(b.BugunDusenler, "bugün düşen varlık yok", b.Varliklar.Any(v => v.GunlukDegisimYuzdesi is not null))}");
        s.AppendLine($"Son 30 günde en çok yükselen: {Siralama(b.DonemYukselenler, "son 30 günde yükselen varlık yok", b.Varliklar.Any(v => v.Donem is not null))}");
        s.AppendLine($"Son 30 günde en çok düşen: {Siralama(b.DonemDusenler, "son 30 günde düşen varlık yok", b.Varliklar.Any(v => v.Donem is not null))}");

        var donemsiz = b.Varliklar.Where(v => v.Donem is null).Select(v => v.Sembol).ToList();
        if (donemsiz.Count > 0)
            s.AppendLine($"30 günlük sıralamaya alınmayanlar (geçmiş eksik): {string.Join(", ", donemsiz)}");

        s.AppendLine("Analist görünümü yalnızca ABD hisseleri için vardır; dış kaynak verisidir, asistanın görüşü değildir. " +
                     "BIST ve dövizde bu veri için kaynak yok.");

        s.Append(b.Kullanici is { } k
            ? $"Kullanıcının durumu (aktif simülasyon \"{k.HesapAdi}\", {k.ParaBirimi}): nakit oranı {YuzdeMetni(k.NakitOrani)} | " +
              (k.Pozisyonlar.Count == 0
                  ? "pozisyon yok"
                  : "pozisyonu olan varlıklar (portföydeki payı): " + string.Join(", ", k.Pozisyonlar.Select(p => $"{p.Sembol} {YuzdeMetni(p.Agirlik)}")))
            : $"Kullanıcının durumu: bilinmiyor ({b.KullaniciEksik}).");
        return s.ToString();
    }

    private static string AnalistMetni(PiyasaVarligi v)
    {
        if (v.Analist is not { } a)
            return v.AnalistEksik ?? "bilinmiyor";
        var h = a.Ham;
        return $"{EgilimMetni(a.Egilim)} (güçlü al {h.GucluAl}, al {h.Al}, tut {h.Tut}, sat {h.Sat}, güçlü sat {h.GucluSat}; " +
               $"toplam {h.Toplam} analist; {h.Kaynak}, {Tarih(h.Donem.ToDateTime(TimeOnly.MinValue))} dönemi)";
    }

    /// <param name="veriVar">Bu sıralama için en az bir varlıkta veri var mı? Yoksa "veri yok" yazılır.</param>
    private static string Siralama(IReadOnlyList<PiyasaHareketi> liste, string bosMetni, bool veriVar) =>
        !veriVar ? "hesaplanamadı (hiçbir varlıkta yeterli veri yok)"
        : liste.Count == 0 ? bosMetni
        : string.Join(" | ", liste.Select(h => $"{h.Sembol} {YuzdeMetni(h.DegisimYuzdesi, isaretli: true)}"));
}
