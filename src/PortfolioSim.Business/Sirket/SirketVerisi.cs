namespace PortfolioSim.Business.Sirket;

/// <summary>
/// Tek bir uçtan (haber, analist, temel veri) gelen sonuç: ya veri ya da neden alınamadığı.
/// Generic: üç uç da aynı biçimde ele alınır; çağıran taraf "veri yoksa nedenini yaz" der, hata fırlatılmaz.
/// </summary>
/// <param name="PlandaKapali">
/// true: uç, kullanılan anahtarın planında kapalı (HTTP 403). Bu bir arıza değil, kalıcı bir sınırdır; arayüz hata
/// mesajı yerine sakin bir not gösterir (ör. "Fiyat hedefi: Finnhub ücretsiz planında kapalı.").
/// </param>
public sealed record UcSonucu<T>(T? Veri, string? Hata, bool PlandaKapali = false) where T : class
{
    public bool Basarili => Veri is not null;

    public static UcSonucu<T> Tamam(T veri) => new(veri, null);

    public static UcSonucu<T> Alinamadi(string neden) => new(null, neden);

    public static UcSonucu<T> Kapali(string neden) => new(null, neden, PlandaKapali: true);

    /// <summary>Başarısız sonucu (nedeni ve "planda kapalı" bilgisiyle) başka bir veri türüne taşır.</summary>
    public UcSonucu<U> HatayiTasi<U>() where U : class => new(null, Hata ?? "bilinmeyen neden", PlandaKapali);
}

/// <summary>Bir haber başlığı (hangi varlıkla ilgili olduğu dahil); tarih UTC. Asistan başlığı kaynağı ve tarihiyle aktarır, yorumlamaz.</summary>
public sealed record HaberBasligi(string Sembol, string Baslik, string Kaynak, DateTime ZamanUtc, string? Adres);

/// <summary>
/// Analist tavsiye eğilimi: bir dönemde (ay) kaç analistin "güçlü al / al / tut / sat / güçlü sat" dediği.
/// Bu ASİSTANIN görüşü değildir; dış kaynaktan gelen veridir (kaynak ve dönem her zaman birlikte yazılır).
/// </summary>
public sealed record AnalistGorunumu(DateOnly Donem, int GucluAl, int Al, int Tut, int Sat, int GucluSat, string Kaynak)
{
    public int Toplam => GucluAl + Al + Tut + Sat + GucluSat;
}

/// <summary>Temel veriler (F/K, 52 haftalık en yüksek/en düşük). Fiyatlar varlığın para birimindedir.</summary>
/// <param name="AlinmaZamaniUtc">Verinin kaynaktan alındığı an (uç ayrıca tarih vermez).</param>
public sealed record TemelVeriler(
    decimal? FiyatKazancOrani,
    decimal? Yuksek52Hafta,
    DateOnly? Yuksek52HaftaTarihi,
    decimal? Dusuk52Hafta,
    DateOnly? Dusuk52HaftaTarihi,
    DateTime AlinmaZamaniUtc,
    string Kaynak);

/// <summary>
/// Analistlerin konsensüs fiyat hedefi (Finnhub stock/price-target). Fiyatlar varlığın para birimindedir.
/// Bu bir TAHMİNDİR, gerçekleşme garantisi yoktur; her zaman kaynak ve tarihiyle gösterilir.
/// </summary>
/// <param name="Ortalama">Konsensüs (ortalama) hedef.</param>
/// <param name="Tarih">Kaynağın verdiği son güncelleme tarihi; yoksa null.</param>
public sealed record FiyatHedefi(decimal Ortalama, decimal? Medyan, decimal? EnYuksek, decimal? EnDusuk, DateOnly? Tarih, string Kaynak);

/// <summary>
/// Bir şirketin dış kaynaktan gelen verileri. <see cref="Destekleniyor"/> false ise (BIST, döviz) hiç istek atılmamıştır;
/// asistan bu verilerin bulunmadığını açıkça söyler.
/// </summary>
public sealed record SirketVerisi(
    string Sembol,
    bool Destekleniyor,
    UcSonucu<IReadOnlyList<HaberBasligi>> Haberler,
    UcSonucu<AnalistGorunumu> Analist,
    UcSonucu<TemelVeriler> Temel,
    UcSonucu<FiyatHedefi> FiyatHedefi)
{
    public const string DesteklenmiyorNedeni = "bu varlık için kaynak yok (şirket verisi yalnızca ABD hisseleri için bağlı)";

    /// <summary>BIST ve döviz varlıkları: uçlar yok, istek atılmaz.</summary>
    public static SirketVerisi Desteklenmeyen(string sembol) => new(sembol, false,
        UcSonucu<IReadOnlyList<HaberBasligi>>.Alinamadi(DesteklenmiyorNedeni),
        UcSonucu<AnalistGorunumu>.Alinamadi(DesteklenmiyorNedeni),
        UcSonucu<TemelVeriler>.Alinamadi(DesteklenmiyorNedeni),
        UcSonucu<FiyatHedefi>.Alinamadi(DesteklenmiyorNedeni));
}
