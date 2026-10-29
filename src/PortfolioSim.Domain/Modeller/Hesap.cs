using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Domain.Modeller;

/// <summary>
/// Kullanıcının simülasyon hesabı. Bakiye dışarıdan set edilemez;
/// sadece ParaYatir/ParaCek (ve bunları kullanan alış/satış metodları) ile değişir.
/// </summary>
public class Hesap
{
    private readonly List<Pozisyon> _pozisyonlar = new();

    public int Id { get; private set; }
    public string SahipAdi { get; private set; } = string.Empty;
    public decimal Bakiye { get; private set; }

    /// <summary>Dışarıya sadece okunabilir liste verilir; ekleme/çıkarma hesabın kendi metodlarıyla yapılır.</summary>
    public IReadOnlyList<Pozisyon> Pozisyonlar => _pozisyonlar;

    // EF Core için parametresiz constructor.
    protected Hesap()
    {
    }

    public Hesap(string sahipAdi, decimal baslangicBakiyesi = 0m)
    {
        if (baslangicBakiyesi < 0)
            throw new ArgumentException("Başlangıç bakiyesi negatif olamaz.", nameof(baslangicBakiyesi));
        SahipAdi = sahipAdi;
        Bakiye = baslangicBakiyesi;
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
            throw new YetersizBakiyeException(Bakiye, tutar);
        Bakiye -= tutar;
    }

    /// <summary>Varlığa ait pozisyonu bulur; yoksa null döner. Eşleştirme sembole göre yapılır.</summary>
    public Pozisyon? PozisyonBul(Varlik varlik) =>
        _pozisyonlar.FirstOrDefault(p => p.Varlik.Sembol == varlik.Sembol);

    /// <summary>Alış: önce parayı çeker (yetersizse hata, hiçbir şey değişmez), sonra pozisyonu artırır.</summary>
    public void AlisUygula(Varlik varlik, decimal adet, decimal fiyat)
    {
        ParaCek(adet * fiyat);

        var pozisyon = PozisyonBul(varlik);
        if (pozisyon is null)
        {
            pozisyon = new Pozisyon(varlik);
            _pozisyonlar.Add(pozisyon);
        }
        pozisyon.Arttir(adet, fiyat);
    }

    /// <summary>Satış: önce pozisyonu azaltır (yetersizse hata), sonra satış tutarını bakiyeye ekler.</summary>
    public void SatisUygula(Varlik varlik, decimal adet, decimal fiyat)
    {
        var pozisyon = PozisyonBul(varlik)
            ?? throw new GecersizEmirException($"{varlik.Sembol} için pozisyon yok.");

        pozisyon.Azalt(adet);
        if (pozisyon.Adet == 0)
            _pozisyonlar.Remove(pozisyon);

        ParaYatir(adet * fiyat);
    }
}
