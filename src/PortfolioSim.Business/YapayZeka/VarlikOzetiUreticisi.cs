using System.Text;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Gorunum;
using PortfolioSim.Business.Kur;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Business.Sirket;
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
///   - ABD hisselerinde şirket verisi (Finnhub): analist görünümü, temel veriler ve son 7 günün haberleri,
///     kaynak ve tarihiyle. BIST/dövizde bu veriler olmadığı açıkça yazılır.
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

    /// <summary>Kaynak yanıt verdi ama son 7 günde haber yok (hata DEĞİL).</summary>
    public const string HaberBulunamadiMetni = "Bu dönemde haber bulunamadı";

    /// <summary>
    /// Haber bölümünün durumu, haber listelenmeyecekse: boş liste → "Bu dönemde haber bulunamadı";
    /// hata → "Haberlere ulaşılamadı: neden" (planda kapalıysa o not). Haber varsa ya da varlık ABD hissesi değilse null.
    /// Boş liste ile hata ayrı tutulur: biri "haber yok", diğeri "bakamadık" demektir.
    /// </summary>
    public static string? HaberDurumu(SirketVerisi? sirket, Piyasa piyasa)
    {
        if (piyasa != Piyasa.ABD || sirket is { Destekleniyor: false })
            return null;
        if (sirket is null)
            return "Haberlere ulaşılamadı: şirket verisi kaynağı yok";
        if (sirket.Haberler.Veri is { } liste)
            return liste.Count == 0 ? HaberBulunamadiMetni : null;
        return sirket.Haberler.PlandaKapali
            ? $"Haberler: {FinnhubSirketVerisiKaynagi.PlandaKapaliMetni}"
            : $"Haberlere ulaşılamadı: {sirket.Haberler.Hata}";
    }

    private readonly PortfoyHesaplayici _hesaplayici;
    private readonly IFiyatSaglayici _fiyatlar;
    private readonly IKurServisi _kur;
    private readonly decimal _komisyonOrani;
    private readonly ISirketVerisiKaynagi? _sirketVerisi;

    /// <param name="komisyonOrani">Emir motorunun oranı (0.001 = binde 1); tahmini maliyet aynı oranla hesaplanır.</param>
    /// <param name="sirketVerisi">Haber/analist/temel veri kaynağı (ABD hisseleri için Finnhub); verilmezse bu bölüm "alınamadı" olur.</param>
    public VarlikOzetiUreticisi(PortfoyHesaplayici hesaplayici, IFiyatSaglayici fiyatlar, IKurServisi kur, decimal komisyonOrani,
        ISirketVerisiKaynagi? sirketVerisi = null)
    {
        _hesaplayici = hesaplayici;
        _fiyatlar = fiyatlar;
        _kur = kur;
        _komisyonOrani = komisyonOrani;
        _sirketVerisi = sirketVerisi;
    }

    /// <summary>
    /// Şirket verisini (haber, analist, temel) getirir. Yalnızca ağa çıkar, veritabanına dokunmaz; bu yüzden arayüz
    /// bunu veritabanı kilidini almadan çağırabilir. Kaynak yoksa null; hata fırlatmaz (bkz. ISirketVerisiKaynagi).
    /// </summary>
    public async Task<SirketVerisi?> SirketVerisiGetirAsync(string sembol, CancellationToken iptal = default)
    {
        string aranan = sembol.Trim().ToUpperInvariant();
        var varlik = VarlikKatalogu.Olustur().FirstOrDefault(v => v.Sembol == aranan);
        if (varlik is null)
            return null;
        if (varlik.Piyasa != Piyasa.ABD)
            return SirketVerisi.Desteklenmeyen(varlik.Sembol);   // BIST/döviz: kaynak yoksa da "uç yok" denir
        return _sirketVerisi is null ? null : await _sirketVerisi.GetirAsync(varlik, iptal);
    }

    /// <summary>Veritabanından hesabı, emirleri ve varlığın fiyat geçmişini okuyup özet metnini üretir.</summary>
    /// <param name="istek">Sembol ve kullanıcının yazdığı adet ("10 adet AAPL"); adet null ise 1 adet için hesaplanır.</param>
    /// <param name="sirket">Önceden alınmış şirket verisi (bkz. SirketVerisiGetirAsync); null ise "alınamadı" yazılır.</param>
    public async Task<VarlikDegerlendirmesi> UretAsync(PortfoySimOturumu oturum, int hesapId, VarlikOzetiIstegi istek,
        SirketVerisi? sirket, DateTime? simdiUtc = null)
    {
        DateTime simdi = simdiUtc ?? DateTime.UtcNow;
        var varlik = oturum.Varliklar.SembolIleGetir(istek.Sembol);
        var hesap = oturum.Hesaplar.Getir(hesapId);
        var emirler = oturum.Emirler.HesabinEmirleri(hesapId);
        // 50 günlük ortalama için daha uzun geçmiş okunur; 30 günlük dönem hesapları kendi içinde süzer.
        var gecmis = oturum.FiyatGecmisi.VarlikGecmisi(varlik.Id, simdi, GorunumKartiHesaplayici.GerekenGecmisGunu);
        var baglam = await HesaplaAsync(varlik, hesap, emirler, gecmis, istek.Adet, simdi);
        var kart = GorunumKartiHesaplayici.Hesapla(varlik, baglam.GuncelFiyat, gecmis, sirket, simdi);
        return new VarlikDegerlendirmesi(varlik.Sembol, MetneCevir(baglam, simdi, sirket, kart), sirket?.Haberler.Veri ?? [], kart,
            HaberDurumu(sirket, varlik.Piyasa));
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
            GorunumKartiHesaplayici.DonemHesapla(kayitlar, guncelFiyat, simdiUtc, DonemGunSayisi),
            PozisyonBul(varlik, portfoy),
            BekleyenEmirler(varlik, hesap, emirler, guncelFiyat),
            AlimHesapla(varlik, guncelFiyat, hesap, portfoy, adet, kur, komisyonOrani));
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
    /// <param name="sirket">Şirket verisi; null ise ABD hissesinde "ulaşılamadı", diğerlerinde "kaynak yok" yazılır.</param>
    /// <param name="kart">Görünüm kartı (koddan hesaplanmış analist, fiyat hedefi ve teknik görünüm); varsa sona eklenir.</param>
    public static string MetneCevir(VarlikBaglami b, DateTime simdiUtc, SirketVerisi? sirket = null, GorunumKarti? kart = null)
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

        SirketBolumu(s, b, sirket);
        if (kart is not null)
            s.AppendLine().Append(GorunumKartiMetni.MetneCevir(kart));
        return s.ToString();
    }

    /// <summary>
    /// Haber, analist ve temel veri bölümü. Her satırda kaynak ve tarih yazılır; alınamayan veri "ulaşılamadı (neden)"
    /// olarak açıkça belirtilir ki model boşluğu tahminle doldurmasın.
    /// </summary>
    /// <summary>Uç sonucu alınamadıysa: planda kapalıysa sakin not, değilse "ulaşılamadı (neden)".</summary>
    private static string Ulasilamadi<T>(UcSonucu<T> sonuc) where T : class =>
        sonuc.PlandaKapali ? $"{FinnhubSirketVerisiKaynagi.PlandaKapaliMetni}." : $"bu veriye ulaşılamadı ({sonuc.Hata}).";

    private static void SirketBolumu(StringBuilder s, VarlikBaglami b, SirketVerisi? sirket)
    {
        s.AppendLine();
        if (sirket is { Destekleniyor: false } || (sirket is null && b.Piyasa != Piyasa.ABD))
        {
            s.Append($"Haberler, analist görünümü ve temel veriler: {SirketVerisi.DesteklenmiyorNedeni}. " +
                     "Bu varlık için yalnızca fiyat geçmişi ve portföy verisi var; kullanıcıya bu verilerin eksik olduğunu açıkça söyle.");
            return;
        }
        if (sirket is null)
        {
            s.Append("Haberler, analist görünümü ve temel veriler: bu verilere ulaşılamadı (şirket verisi kaynağı yok).");
            return;
        }

        var fpb = b.FiyatParaBirimi;

        s.AppendLine(sirket.Analist.Veri is { } an
            ? $"Analist görünümü ({an.Kaynak}, {Tarih(an.Donem.ToDateTime(TimeOnly.MinValue))} dönemi; asistanın görüşü değil, dış kaynak verisi): " +
              $"güçlü al {an.GucluAl}, al {an.Al}, tut {an.Tut}, sat {an.Sat}, güçlü sat {an.GucluSat} (toplam {an.Toplam} analist)"
            : $"Analist görünümü: {Ulasilamadi(sirket.Analist)}");

        if (sirket.Temel.Veri is { } t)
        {
            var parcalar = new List<string>();
            if (t.FiyatKazancOrani is { } fk)
                parcalar.Add($"F/K {fk.ToString("0.##", Tr)}");
            if (t.Yuksek52Hafta is { } y)
                parcalar.Add($"52 hafta en yüksek {BirimFiyat(y, fpb)}" + (t.Yuksek52HaftaTarihi is { } yt ? $" ({Tarih(yt.ToDateTime(TimeOnly.MinValue))})" : ""));
            if (t.Dusuk52Hafta is { } d)
                parcalar.Add($"52 hafta en düşük {BirimFiyat(d, fpb)}" + (t.Dusuk52HaftaTarihi is { } dt ? $" ({Tarih(dt.ToDateTime(TimeOnly.MinValue))})" : ""));
            s.AppendLine($"Temel veriler ({t.Kaynak}, {Tarih(t.AlinmaZamaniUtc.ToLocalTime())} itibarıyla): {string.Join(" | ", parcalar)}");
        }
        else
        {
            s.AppendLine($"Temel veriler: {Ulasilamadi(sirket.Temel)}");
        }

        if (sirket.Haberler.Veri is not { } haberler)
            s.Append($"Son {FinnhubSirketVerisiKaynagi.HaberGunSayisi} günün haberleri: {Ulasilamadi(sirket.Haberler)}");
        else if (haberler.Count == 0)   // hata değil: kaynak yanıt verdi, liste boş
            s.Append($"Son {FinnhubSirketVerisiKaynagi.HaberGunSayisi} günün haberleri: {HaberBulunamadiMetni} " +
                     $"({FinnhubSirketVerisiKaynagi.Kaynak} yanıt verdi, liste boş; bu bir erişim hatası değildir).");
        else
            s.Append($"Son {FinnhubSirketVerisiKaynagi.HaberGunSayisi} günün haberleri (en fazla {FinnhubSirketVerisiKaynagi.EnFazlaHaber}, en yeni önce; " +
                     "başlıkları yorumlamadan, kaynak ve tarihiyle aktar):" + Environment.NewLine +
                     string.Join(Environment.NewLine, haberler.Select(h => $"- {Tarih(h.ZamanUtc.ToLocalTime())} · {h.Kaynak} — {h.Baslik}")));
    }
}
