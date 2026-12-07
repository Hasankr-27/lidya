using PortfolioSim.Data.Baglam;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Data.Depolar;

/// <summary>Planda kapalı olduğu öğrenilmiş API uçları tablosu (sağlayıcı + uç başına tek kayıt).</summary>
public class KapaliUcDeposu : VeriDeposu<KapaliUc>
{
    public KapaliUcDeposu(PortfolioSimContext baglam) : base(baglam)
    {
    }

    public KapaliUc? Getir(string saglayici, string uc) =>
        Baglam.KapaliUclar.FirstOrDefault(k => k.Saglayici == saglayici && k.Uc == uc);

    /// <summary>Ucu kapalı olarak yazar: kaydı varsa günceller, yoksa ekler.</summary>
    public void EkleVeyaGuncelle(string saglayici, string uc, string anahtarIzi, int httpKodu, DateTime zaman)
    {
        var mevcut = Getir(saglayici, uc);
        if (mevcut is null)
            Ekle(new KapaliUc(saglayici, uc, anahtarIzi, httpKodu, zaman));
        else
            mevcut.Guncelle(anahtarIzi, httpKodu, zaman);
        Kaydet();
    }

    /// <summary>Uç artık açık (başarılı yanıt geldi): kaydı siler.</summary>
    public void Kaldir(string saglayici, string uc)
    {
        if (Getir(saglayici, uc) is { } mevcut)
        {
            Sil(mevcut);
            Kaydet();
        }
    }
}
