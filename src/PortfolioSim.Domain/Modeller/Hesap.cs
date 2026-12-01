using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Domain.Modeller;

/// <summary>
/// Kullanıcının simülasyon hesabı. Tek bir para birimi vardır (varsayılan TRY).
/// Bakiye dışarıdan set edilemez; sadece ParaYatir/ParaCek (ve bunları kullanan alış/satış) ile değişir.
/// </summary>
public class Hesap
{
    private readonly List<Pozisyon> _pozisyonlar = new();

    public int Id { get; private set; }
    public string Ad { get; private set; } = string.Empty;
    public ParaBirimi ParaBirimi { get; private set; } = ParaBirimi.TRY;
    public decimal Bakiye { get; private set; }

    /// <summary>Simülasyonun başlatıldığı an (UTC).</summary>
    public DateTime OlusturmaZamani { get; private set; }

    /// <summary>Simülasyonun en son açıldığı an (UTC); hiç açılmadıysa null. Uygulama açılışta en son kullanılanı açar.</summary>
    public DateTime? SonKullanimZamani { get; private set; }

    /// <summary>Dışarıya salt okunur liste verilir; değişiklik sadece hesabın kendi metodlarıyla yapılır.</summary>
    public IReadOnlyList<Pozisyon> Pozisyonlar => _pozisyonlar;

    // EF Core için parametresiz constructor.
    protected Hesap()
    {
    }

    public Hesap(string ad, ParaBirimi paraBirimi = ParaBirimi.TRY)
    {
        if (string.IsNullOrWhiteSpace(ad))
            throw new ArgumentException("Hesap adı boş olamaz.", nameof(ad));

        Ad = ad.Trim();
        ParaBirimi = paraBirimi;
        OlusturmaZamani = DateTime.UtcNow;
    }

    /// <summary>Simülasyon açıldığında çağrılır; "en son kullanılan" bu zamana göre bulunur.</summary>
    public void KullanildiOlarakIsaretle(DateTime zamanUtc) => SonKullanimZamani = zamanUtc;

    public void AdDegistir(string yeniAd)
    {
        if (string.IsNullOrWhiteSpace(yeniAd))
            throw new ArgumentException("Hesap adı boş olamaz.", nameof(yeniAd));
        Ad = yeniAd.Trim();
    }

    public void ParaYatir(decimal tutar)
    {
        if (tutar <= 0)
            throw new ArgumentException("Yatırılacak tutar sıfırdan büyük olmalı.", nameof(tutar));
        Bakiye += tutar;
    }

    public void ParaCek(decimal tutar)
    {
        if (tutar <= 0)
            throw new ArgumentException("Çekilecek tutar sıfırdan büyük olmalı.", nameof(tutar));
        if (tutar > Bakiye)
            throw new YetersizBakiyeException(Bakiye, tutar, ParaBirimi);
        Bakiye -= tutar;
    }

    /// <summary>Varlığa ait pozisyonu bulur; yoksa null döner. Eşleştirme sembole göre yapılır.</summary>
    public Pozisyon? PozisyonBul(Varlik varlik) =>
        _pozisyonlar.FirstOrDefault(p => p.Varlik.Sembol == varlik.Sembol);

    /// <summary>
    /// Alış: önce parayı çeker (yetmezse YetersizBakiyeException, hiçbir şey değişmez), sonra pozisyonu artırır.
    /// </summary>
    /// <param name="toplamTutar">Ödenecek toplam tutar, hesap para biriminde (komisyon dahil).</param>
    public void AlisUygula(Varlik varlik, decimal adet, decimal toplamTutar)
    {
        ParaCek(toplamTutar);

        var pozisyon = PozisyonBul(varlik);
        if (pozisyon is null)
        {
            pozisyon = new Pozisyon(this, varlik);
            _pozisyonlar.Add(pozisyon);
        }
        pozisyon.Arttir(adet, toplamTutar);
    }

    /// <summary>
    /// Satış: önce pozisyonu azaltır (yetmezse YetersizPozisyonException, hiçbir şey değişmez), sonra parayı yatırır.
    /// </summary>
    /// <param name="netTutar">Hesaba geçecek tutar, hesap para biriminde (komisyon düşülmüş). Negatif olamaz.</param>
    public void SatisUygula(Varlik varlik, decimal adet, decimal netTutar)
    {
        // Komisyon satış tutarını aşıyorsa satış hesaptan para götürür; bunu sessizce geçmek yerine reddediyoruz.
        // Kontrol pozisyona dokunmadan önce yapılır, böylece hata durumunda hiçbir şey değişmez.
        if (netTutar < 0)
            throw new GecersizEmirException(
                $"{varlik.Sembol} satışında komisyon satış tutarını aşıyor (net {netTutar:N2} {ParaBirimi}).");

        var pozisyon = PozisyonBul(varlik)
            ?? throw new YetersizPozisyonException(varlik.Sembol, 0, adet);

        pozisyon.Azalt(adet);
        if (pozisyon.Adet == 0)
            _pozisyonlar.Remove(pozisyon);

        if (netTutar > 0)
            ParaYatir(netTutar);
    }
}
