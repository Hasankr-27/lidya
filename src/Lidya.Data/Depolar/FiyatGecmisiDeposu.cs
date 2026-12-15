using Microsoft.EntityFrameworkCore;
using Lidya.Data.Baglam;
using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;

namespace Lidya.Data.Depolar;

/// <summary>Fiyat geçmişi tablosuna özel sorgular.</summary>
public class FiyatGecmisiDeposu : VeriDeposu<FiyatKaydi>
{
    public FiyatGecmisiDeposu(LidyaContext baglam) : base(baglam)
    {
    }

    /// <summary>
    /// Grafikte gösterilecek kayıtlar: <paramref name="dakikalikBaslangic"/>'tan sonraki dakikalık kayıtlar ve
    /// <paramref name="gunlukBaslangic"/>'tan sonraki günlük kayıtlar, eskiden yeniye, varlık bilgisiyle.
    /// Salt okunur (AsNoTracking): binlerce kayıt EF'nin değişiklik takibine girip belleği şişirmesin.
    /// </summary>
    public IReadOnlyList<FiyatKaydi> GosterimKayitlari(DateTime dakikalikBaslangic, DateTime gunlukBaslangic) =>
        Baglam.FiyatGecmisi
            .AsNoTracking()
            .Include(f => f.Varlik)
            .Where(f => (f.Tur == FiyatKaydiTuru.Dakikalik && f.Zaman >= dakikalikBaslangic)
                     || (f.Tur == FiyatKaydiTuru.Gunluk && f.Zaman >= gunlukBaslangic))
            .OrderBy(f => f.Zaman)
            .ToList();

    /// <summary>
    /// Tek bir varlığın <paramref name="baslangic"/>'tan sonraki tüm kayıtları (dakikalık + günlük), eskiden yeniye.
    /// Asistanın varlık özeti (30 günlük değişim, aralık) bunu kullanır. Salt okunur.
    /// </summary>
    public IReadOnlyList<FiyatKaydi> VarlikKayitlari(int varlikId, DateTime baslangic) =>
        Baglam.FiyatGecmisi
            .AsNoTracking()
            .Where(f => f.VarlikId == varlikId && f.Zaman >= baslangic)
            .OrderBy(f => f.Zaman)
            .ToList();

    /// <summary>Her varlığın en son DAKİKALIK kaydının zamanı (VarlikId → Zaman). Hiç kaydı olmayan varlık listede yoktur.</summary>
    public Dictionary<int, DateTime> SonDakikalikKayitZamanlari() =>
        Baglam.FiyatGecmisi
            .Where(f => f.Tur == FiyatKaydiTuru.Dakikalik)
            .GroupBy(f => f.VarlikId)
            .Select(g => new { VarlikId = g.Key, Son = g.Max(f => f.Zaman) })
            .ToDictionary(x => x.VarlikId, x => DateTime.SpecifyKind(x.Son, DateTimeKind.Utc));

    /// <summary>Her varlığın en son DAKİKALIK kaydının fiyatı. Aykırı fiyat filtresinin başlangıç noktası.</summary>
    public List<(int VarlikId, string Sembol, decimal Fiyat)> SonDakikalikFiyatlar() =>
        Baglam.FiyatGecmisi
            .AsNoTracking()
            .Where(f => f.Tur == FiyatKaydiTuru.Dakikalik)
            .Select(f => new { f.VarlikId, f.Varlik.Sembol, f.Zaman, f.Fiyat })
            .ToList()   // "grubun en son kaydı" bellekte seçilir (SQLite sağlayıcısı MaxBy'ı çeviremez)
            .GroupBy(x => x.VarlikId)
            .Select(g => g.MaxBy(x => x.Zaman)!)
            .Select(x => (x.VarlikId, x.Sembol, x.Fiyat))
            .ToList();

    /// <summary>Her varlığın türüne bakmadan (dakikalık ya da günlük) en son kaydının fiyatı.</summary>
    public List<(int VarlikId, string Sembol, decimal Fiyat)> SonFiyatlar() =>
        Baglam.FiyatGecmisi
            .AsNoTracking()
            .Select(f => new { f.VarlikId, f.Varlik.Sembol, f.Zaman, f.Fiyat })
            .ToList()   // "grubun en son kaydı" bellekte seçilir (SQLite sağlayıcısı MaxBy'ı çeviremez)
            .GroupBy(x => x.VarlikId)
            .Select(g => g.MaxBy(x => x.Zaman)!)
            .Select(x => (x.VarlikId, x.Sembol, x.Fiyat))
            .ToList();

    /// <summary>Veritabanının tamamını verilen dosyaya yedekler (bkz. VeritabaniYedegi).</summary>
    public void VeritabaniniYedekle(string hedefYol) => VeritabaniYedegi.Al(Baglam, hedefYol);

    /// <summary>Bir varlığın TÜM fiyat geçmişini (dakikalık + günlük) tek SQL komutuyla siler; silinen kayıt sayısını döner.</summary>
    public int VarlikKayitlariniSil(int varlikId) =>
        Baglam.FiyatGecmisi.Where(f => f.VarlikId == varlikId).ExecuteDelete();

    /// <summary>Tüm DAKİKALIK kayıtlar, varlık ve zamana göre sıralı (bakım taraması için). Salt okunur.</summary>
    public IReadOnlyList<FiyatKaydi> DakikalikKayitlar() =>
        Baglam.FiyatGecmisi
            .AsNoTracking()
            .Include(f => f.Varlik)
            .Where(f => f.Tur == FiyatKaydiTuru.Dakikalik)
            .OrderBy(f => f.VarlikId).ThenBy(f => f.Zaman)
            .ToList();

    /// <summary>Verilen Id'lerdeki kayıtları tek SQL komutuyla siler; silinen kayıt sayısını döner.</summary>
    public int IdIleSil(IReadOnlyCollection<long> idler) =>
        idler.Count == 0 ? 0 : Baglam.FiyatGecmisi.Where(f => idler.Contains(f.Id)).ExecuteDelete();

    /// <summary>
    /// Verilen andan sonraki GÜNLÜK kayıtların zamanları, varlık başına (VarlikId → zamanlar).
    /// Geçmiş doldurucu "hangi günler eksik?" sorusunu buna bakarak cevaplar.
    /// </summary>
    public Dictionary<int, HashSet<DateTime>> GunlukKayitZamanlari(DateTime baslangic) =>
        Baglam.FiyatGecmisi
            .AsNoTracking()
            .Where(f => f.Tur == FiyatKaydiTuru.Gunluk && f.Zaman >= baslangic)
            .Select(f => new { f.VarlikId, f.Zaman })
            .ToList()
            .GroupBy(x => x.VarlikId)
            .ToDictionary(g => g.Key, g => g.Select(x => DateTime.SpecifyKind(x.Zaman, DateTimeKind.Utc)).ToHashSet());

    /// <summary>
    /// Kayıtları ekler ve yazar. Başarılı da olsa başarısız da olsa kayıtlar sonra takipten çıkarılır:
    /// uzun süre açık oturumda bellek birikmesin, yazılamayan kayıt da bir sonraki (örn. emir) kaydına karışmasın.
    /// </summary>
    public void TopluEkle(IReadOnlyList<FiyatKaydi> kayitlar)
    {
        if (kayitlar.Count == 0)
            return;

        Baglam.FiyatGecmisi.AddRange(kayitlar);
        try
        {
            Baglam.SaveChanges();
        }
        catch (DbUpdateException ex)
        {
            throw new VeriKaydedilemediException($"Fiyat geçmişi kaydedilemedi: {ex.InnerException?.Message ?? ex.Message}", ex);
        }
        finally
        {
            foreach (var kayit in kayitlar)
                Baglam.Entry(kayit).State = EntityState.Detached;
        }
    }

    /// <summary>Verilen türdeki, verilen andan ESKİ kayıtları tek SQL komutuyla siler; silinen kayıt sayısını döner.</summary>
    public int ZamandanOnceSil(FiyatKaydiTuru tur, DateTime sinirUtc) =>
        Baglam.FiyatGecmisi.Where(f => f.Tur == tur && f.Zaman < sinirUtc).ExecuteDelete();
}
