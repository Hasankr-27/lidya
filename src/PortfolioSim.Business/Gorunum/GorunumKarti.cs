using PortfolioSim.Business.Sirket;
using PortfolioSim.Business.YapayZeka;
using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Business.Gorunum;

/// <summary>Analistlerin genel eğilimi, al/tut/sat sayılarından KODLA çıkarılır (yapay zeka üretmez).</summary>
public enum AnalistEgilimi
{
    /// <summary>Analistlerin yarıdan fazlası "al" ya da "güçlü al" diyor.</summary>
    Olumlu,

    /// <summary>Analistlerin yarıdan fazlası "sat" ya da "güçlü sat" diyor.</summary>
    Olumsuz,

    /// <summary>Hiçbir taraf yarıyı geçmiyor (çoğunluk "tut" ya da dağınık).</summary>
    Karisik,
}

/// <summary>Güncel fiyatın dönemin en düşük–en yüksek aralığındaki yeri.</summary>
public enum AraliktakiKonum
{
    AltUcteBir,
    OrtaUcteBir,
    UstUcteBir,

    /// <summary>En düşük ile en yüksek aynı (aralık yok) ya da geçmiş yok.</summary>
    Belirsiz,
}

/// <summary>Analist sayılarının yorumu. Oranlar toplam analist sayısına göre yüzdedir (1 basamak).</summary>
/// <param name="Ham">Kaynaktan gelen sayılar (kaynak adı ve dönem dahil).</param>
public sealed record AnalistOzeti(AnalistEgilimi Egilim, int Al, int Tut, int Sat, decimal AlOrani, decimal TutOrani, decimal SatOrani,
    AnalistGorunumu Ham);

/// <summary>Konsensüs fiyat hedefinin güncel fiyata göre farkı. Fiyatlar varlığın para birimindedir.</summary>
/// <param name="FarkYuzdesi">(hedef − güncel) / güncel × 100; pozitifse hedef güncel fiyatın üstünde.</param>
public sealed record FiyatHedefiOzeti(decimal Hedef, decimal GuncelFiyat, decimal FarkYuzdesi, FiyatHedefi Ham)
{
    /// <summary>+1: hedef üstte (▲), −1: altta (▼), 0: eşit.</summary>
    public int Yon => Math.Sign(FarkYuzdesi);
}

/// <summary>
/// Basit hareketli ortalama: son <see cref="GunSayisi"/> günlük kapanışın aritmetik ortalaması.
/// Yeterli kapanış yoksa <see cref="Deger"/> null'dır (eksik veri açıkça yazılır, uydurulmaz).
/// </summary>
/// <param name="MevcutKapanis">Elde kaç günlük kapanış var.</param>
/// <param name="FarkYuzdesi">Güncel fiyatın ortalamaya göre farkı (%); ortalama yoksa null.</param>
public sealed record HareketliOrtalama(int GunSayisi, decimal? Deger, int MevcutKapanis, decimal? FarkYuzdesi)
{
    public bool Yeterli => Deger is not null;
}

/// <summary>Fiyat geçmişinden hesaplanan teknik görünüm (aritmetik; tahmin değildir).</summary>
/// <param name="Donem">Son 30 günün değişimi ve aralığı; geçmiş yoksa null.</param>
/// <param name="KonumYuzdesi">Güncel fiyatın aralıktaki yeri: 0 = en düşük, 100 = en yüksek; belirsizse null.</param>
public sealed record TeknikGorunum(
    DonemOzeti? Donem,
    decimal? KonumYuzdesi,
    AraliktakiKonum Konum,
    HareketliOrtalama Ortalama20,
    HareketliOrtalama Ortalama50);

/// <summary>
/// Seçili varlığın "Görünüm" kartı. İçindeki HER DEĞER koddan hesaplanır; yapay zeka yalnızca bu değerleri açıklar.
/// ABD hisselerinde analist görünümü ve fiyat hedefi (Finnhub) vardır; BIST ve dövizde yalnızca teknik görünüm.
/// </summary>
/// <param name="AnalistVerisiVar">false: BIST/döviz — analist ve fiyat hedefi bölümleri "veri yok" der.</param>
public sealed record GorunumKarti(
    string Sembol,
    string Ad,
    Piyasa Piyasa,
    ParaBirimi ParaBirimi,
    decimal GuncelFiyat,
    DateTime HesaplanmaZamaniUtc,
    bool AnalistVerisiVar,
    UcSonucu<AnalistOzeti> Analist,
    UcSonucu<FiyatHedefiOzeti> FiyatHedefi,
    TeknikGorunum Teknik)
{
    /// <summary>Kartın altındaki sabit uyarı.</summary>
    public const string SabitUyari =
        "Analist beklentileri bir tahmindir, gerçekleşme garantisi yoktur. Bu kart bilgi amaçlıdır, yatırım tavsiyesi değildir.";

    /// <summary>Teknik görünüm bölümünün notu.</summary>
    public const string TeknikNotu = "Geçmiş veriden hesaplanmıştır; aritmetiktir, tahmin değildir.";
}
