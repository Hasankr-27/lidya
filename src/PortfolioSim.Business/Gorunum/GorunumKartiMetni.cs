using System.Text;
using PortfolioSim.Business.YapayZeka;
using static PortfolioSim.Business.YapayZeka.OzetBicimi;

namespace PortfolioSim.Business.Gorunum;

/// <summary>Kartın bölümleri (ekranda başlık olarak gösterilir).</summary>
public enum KartBolumu
{
    Analist,
    FiyatHedefi,
    Teknik,
}

/// <summary>Satırın anlamı; arayüz rengi buna göre seçer (Olumlu yeşil, Olumsuz kırmızı, Eksik soluk...).</summary>
public enum KartTonu
{
    Notr,
    Olumlu,
    Olumsuz,
    Karisik,
    Eksik,
    Kaynak,
    Not,
}

/// <summary>Kartın tek satırı: "Etiket: Değer".</summary>
public sealed record KartSatiri(KartBolumu Bolum, string Etiket, string Deger, KartTonu Ton);

/// <summary>
/// Görünüm kartını satırlara ve modelin okuyacağı metne çevirir. Ekrandaki kart da modele giden metin de
/// AYNI satırlardan üretilir; böylece ikisi asla farklı sayı göstermez.
/// </summary>
public static class GorunumKartiMetni
{
    /// <summary>Modele giden bölümün başlığı.</summary>
    public const string Baslik = "GÖRÜNÜM KARTI";

    /// <summary>Uç planda kapalıyken (HTTP 403) gösterilen sakin not; satırın etiketiyle "Fiyat hedefi: Finnhub ücretsiz planında kapalı." olur.</summary>
    public const string PlandaKapaliNotu = Sirket.FinnhubSirketVerisiKaynagi.PlandaKapaliMetni + ".";

    public static string BolumAdi(KartBolumu b) => b switch
    {
        KartBolumu.Analist => "Analist görünümü",
        KartBolumu.FiyatHedefi => "Fiyat hedefi",
        _ => "Teknik görünüm",
    };

    public static string EgilimMetni(AnalistEgilimi e) => e switch
    {
        AnalistEgilimi.Olumlu => "Olumlu ▲",
        AnalistEgilimi.Olumsuz => "Olumsuz ▼",
        _ => "Karışık",
    };

    public static string KonumMetni(AraliktakiKonum k) => k switch
    {
        AraliktakiKonum.AltUcteBir => "alt üçte bir",
        AraliktakiKonum.OrtaUcteBir => "orta üçte bir",
        AraliktakiKonum.UstUcteBir => "üst üçte bir",
        _ => "belirsiz",
    };

    public static IReadOnlyList<KartSatiri> Satirlar(GorunumKarti k)
    {
        var satirlar = new List<KartSatiri>();
        AnalistSatirlari(k, satirlar);
        HedefSatirlari(k, satirlar);
        TeknikSatirlari(k, satirlar);
        return satirlar;
    }

    private static void AnalistSatirlari(GorunumKarti k, List<KartSatiri> s)
    {
        const KartBolumu b = KartBolumu.Analist;
        if (!k.AnalistVerisiVar)
        {
            s.Add(new(b, "Durum", "Bu varlık için analist verisi yok (yalnızca ABD hisseleri için Finnhub bağlı).", KartTonu.Eksik));
            return;
        }
        if (k.Analist.PlandaKapali)
        {
            // Plan sınırı bir arıza değil: hata mesajı yerine sakin bir not.
            s.Add(new(b, "Analist eğilimi", PlandaKapaliNotu, KartTonu.Not));
            return;
        }
        if (k.Analist.Veri is not { } a)
        {
            s.Add(new(b, "Durum", $"Veriye ulaşılamadı ({k.Analist.Hata}).", KartTonu.Eksik));
            return;
        }

        var ton = a.Egilim switch
        {
            AnalistEgilimi.Olumlu => KartTonu.Olumlu,
            AnalistEgilimi.Olumsuz => KartTonu.Olumsuz,
            _ => KartTonu.Karisik,
        };
        var h = a.Ham;
        s.Add(new(b, "Eğilim", EgilimMetni(a.Egilim), ton));
        s.Add(new(b, "Sayılar",
            $"Al {a.Al} (güçlü al {h.GucluAl} + al {h.Al}) · Tut {a.Tut} · Sat {a.Sat} (sat {h.Sat} + güçlü sat {h.GucluSat}) — " +
            $"toplam {h.Toplam} analist; al {YuzdeMetni(a.AlOrani)}, tut {YuzdeMetni(a.TutOrani)}, sat {YuzdeMetni(a.SatOrani)}",
            KartTonu.Notr));
        s.Add(new(b, "Kaynak", $"{h.Kaynak}, {Tarih(h.Donem.ToDateTime(TimeOnly.MinValue))} dönemi", KartTonu.Kaynak));
    }

    private static void HedefSatirlari(GorunumKarti k, List<KartSatiri> s)
    {
        const KartBolumu b = KartBolumu.FiyatHedefi;
        if (!k.AnalistVerisiVar)
        {
            s.Add(new(b, "Durum", "Bu varlık için fiyat hedefi verisi yok (yalnızca ABD hisseleri).", KartTonu.Eksik));
            return;
        }
        if (k.FiyatHedefi.PlandaKapali)
        {
            s.Add(new(b, "Fiyat hedefi", PlandaKapaliNotu, KartTonu.Not));
            return;
        }
        if (k.FiyatHedefi.Veri is not { } f)
        {
            s.Add(new(b, "Durum", $"Veriye ulaşılamadı ({k.FiyatHedefi.Hata}).", KartTonu.Eksik));
            return;
        }

        string ok = f.Yon > 0 ? " ▲" : f.Yon < 0 ? " ▼" : "";
        var ton = f.Yon > 0 ? KartTonu.Olumlu : f.Yon < 0 ? KartTonu.Olumsuz : KartTonu.Notr;
        s.Add(new(b, "Konsensüs hedef",
            $"{BirimFiyat(f.Hedef, k.ParaBirimi)} — güncel fiyata ({BirimFiyat(f.GuncelFiyat, k.ParaBirimi)}) göre {YuzdeMetni(f.FarkYuzdesi, isaretli: true)}{ok}",
            ton));
        if (f.Ham is { EnDusuk: { } dusuk, EnYuksek: { } yuksek })
            s.Add(new(b, "Hedef aralığı", $"{BirimFiyat(dusuk, k.ParaBirimi)} – {BirimFiyat(yuksek, k.ParaBirimi)}", KartTonu.Notr));
        string tarih = f.Ham.Tarih is { } t ? $", {Tarih(t.ToDateTime(TimeOnly.MinValue))}" : "";
        s.Add(new(b, "Kaynak", f.Ham.Kaynak + tarih, KartTonu.Kaynak));
    }

    private static void TeknikSatirlari(GorunumKarti k, List<KartSatiri> s)
    {
        const KartBolumu b = KartBolumu.Teknik;
        var t = k.Teknik;
        var pb = k.ParaBirimi;

        if (t.Donem is { } d)
        {
            int gecmisGunu = (int)(k.HesaplanmaZamaniUtc - d.IlkKayitZamani).TotalDays;
            string kisa = gecmisGunu < d.GunSayisi - 5 ? $" (yalnızca {Math.Max(1, gecmisGunu)} günlük geçmiş var)" : "";
            s.Add(new(b, $"{d.GunSayisi} günlük değişim",
                $"{YuzdeMetni(d.DegisimYuzdesi, isaretli: true)} ({Tarih(d.IlkKayitZamani.ToLocalTime())} itibarıyla){kisa}", KartTonu.Notr));
            s.Add(new(b, "Dönem aralığı", $"en düşük {BirimFiyat(d.EnDusuk, pb)} – en yüksek {BirimFiyat(d.EnYuksek, pb)}", KartTonu.Notr));
            s.Add(new(b, "Aralıktaki konum", t.KonumYuzdesi is { } kz
                ? $"{KonumMetni(t.Konum)} (en düşük %0, en yüksek %100 ise %{kz.ToString("0", Tr)})"
                : "belirsiz (aralık yok)", KartTonu.Notr));
        }
        else
        {
            s.Add(new(b, $"{GorunumKartiHesaplayici.DonemGunSayisi} günlük değişim",
                "Fiyat geçmişi yok; değişim, aralık ve konum hesaplanamadı.", KartTonu.Eksik));
        }

        s.Add(OrtalamaSatiri(t.Ortalama20, pb));
        s.Add(OrtalamaSatiri(t.Ortalama50, pb));
        s.Add(new(b, "Not", GorunumKarti.TeknikNotu, KartTonu.Not));
    }

    private static KartSatiri OrtalamaSatiri(HareketliOrtalama o, Domain.Enums.ParaBirimi pb)
    {
        string etiket = $"{o.GunSayisi} günlük ortalama";
        if (o.Deger is not { } deger)
            return new(KartBolumu.Teknik, etiket,
                $"Yetersiz veri ({o.MevcutKapanis} günlük kapanış var, {o.GunSayisi} gerekli).", KartTonu.Eksik);

        decimal fark = o.FarkYuzdesi!.Value;
        string yer = fark > 0 ? $"fiyat ortalamanın {YuzdeMetni(Math.Abs(fark))} üstünde"
            : fark < 0 ? $"fiyat ortalamanın {YuzdeMetni(Math.Abs(fark))} altında"
            : "fiyat ortalamaya eşit";
        return new(KartBolumu.Teknik, etiket, $"{BirimFiyat(deger, pb)} — {yer}", KartTonu.Notr);
    }

    /// <summary>
    /// Modele giden metin. Başlıkta modelin rolü yazılır: değerleri açıklar, kendi yönlü tahminini eklemez.
    /// </summary>
    public static string MetneCevir(GorunumKarti k)
    {
        var s = new StringBuilder();
        s.AppendLine($"{Baslik}: {k.Sembol} (değerleri KOD hesapladı; sen yalnızca Türkçe açıkla ve ne anlama geldiğini anlat. " +
                     "Kendi yönlü tahminini ekleme: \"analistler şöyle bekliyor\" diyebilirsin, \"bence yükselir\" diyemezsin.)");
        foreach (var bolum in Satirlar(k).GroupBy(x => x.Bolum))
        {
            s.AppendLine($"{BolumAdi(bolum.Key)}:");
            foreach (var satir in bolum)
                s.AppendLine($"- {satir.Etiket}: {satir.Deger}");
        }
        s.Append($"Kartın sabit uyarısı: \"{GorunumKarti.SabitUyari}\"");
        return s.ToString();
    }
}
