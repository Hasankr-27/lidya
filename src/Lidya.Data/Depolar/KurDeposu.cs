using Lidya.Data.Baglam;
using Lidya.Domain.Modeller;

namespace Lidya.Data.Depolar;

/// <summary>Günlük kur önbelleği tablosu.</summary>
public class KurDeposu : VeriDeposu<KurKaydi>
{
    public KurDeposu(LidyaContext baglam) : base(baglam)
    {
    }

    /// <summary>Yeni kurları yazar: para biriminin kaydı varsa günceller, yoksa ekler.</summary>
    public void EkleVeyaGuncelle(IReadOnlyList<KurKaydi> kurlar)
    {
        var mevcutlar = Baglam.Kurlar.ToList();
        foreach (var yeni in kurlar)
        {
            var mevcut = mevcutlar.FirstOrDefault(k => k.ParaBirimi == yeni.ParaBirimi);
            if (mevcut is null)
                Ekle(yeni);
            else
                mevcut.Guncelle(yeni.TlKarsiligi, yeni.KurTarihi, yeni.CekilmeZamani, yeni.Kaynak);
        }
        Kaydet();
    }
}
