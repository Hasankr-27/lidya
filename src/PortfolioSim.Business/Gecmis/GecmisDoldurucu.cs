using Microsoft.EntityFrameworkCore;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Data.Baglam;
using PortfolioSim.Data.Depolar;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Gecmis;

/// <summary>Bir doldurma çalışmasının sonucu: eklenen kayıtlar ve okunabilir günlük satırları.</summary>
public sealed class DoldurmaRaporu
{
    private readonly List<FiyatKaydi> _eklenenler = new();

    public IReadOnlyList<FiyatKaydi> Eklenenler => _eklenenler;
    public List<string> Gunluk { get; } = new();

    internal void Ekle(IReadOnlyList<FiyatKaydi> kayitlar) => _eklenenler.AddRange(kayitlar);

    /// <summary>Tek satırlık özet: "Geçmiş tamamlandı: TCMB 150, Simüle geçmiş 150 kayıt." / "Eksik gün yok."</summary>
    public string Ozet => _eklenenler.Count == 0
        ? "Fiyat geçmişi güncel, eksik gün yok."
        : "Fiyat geçmişi tamamlandı: " + string.Join(", ",
            _eklenenler.GroupBy(k => k.Kaynak).Select(g => $"{g.Key} {g.Count()}")) + " kayıt.";
}

/// <summary>
/// Günlük fiyat geçmişini doldurur: son N iş gününden (bkz. <see cref="GunlukPencere"/>) her varlık için EKSİK
/// olan günleri bulur ve varlığı destekleyen kaynağa (TCMB, Finnhub, simüle) sorar.
///   - İlk açılışta tablo boşsa tüm pencere doldurulur.
///   - Sonraki açılışlarda yalnızca eksik günler (örn. aradaki yeni iş günleri) istenir; eksik yoksa hiç istek atılmaz.
/// Arayüzü kilitlemesin diye arka planda çağrılır ve KENDİ kısa ömürlü veritabanı bağlamını açar
/// (uygulamanın ana oturumundan bağımsız). Kaynak hataları günlüğe yazılır, doldurma devam eder.
/// </summary>
public class GecmisDoldurucu
{
    private readonly DbContextOptions<PortfolioSimContext> _ayarlar;
    private readonly IReadOnlyList<IGecmisFiyatKaynagi> _kaynaklar;
    private readonly TimeProvider _zaman;
    private readonly int _gunSayisi;

    public GecmisDoldurucu(DbContextOptions<PortfolioSimContext> ayarlar, IEnumerable<IGecmisFiyatKaynagi> kaynaklar,
        TimeProvider? zaman = null, int gunSayisi = GunlukPencere.VarsayilanGunSayisi)
    {
        _ayarlar = ayarlar;
        _kaynaklar = kaynaklar.ToList();
        _zaman = zaman ?? TimeProvider.System;
        _gunSayisi = gunSayisi;
    }

    /// <summary>
    /// Uygulamanın varsayılan kurulumu: yerel SQLite dosyası + TCMB arşivi + Finnhub mum verisi + simüle BIST geçmişi.
    /// Arayüz Data katmanını bilmeden kullanabilsin diye.
    /// </summary>
    /// <param name="guncelFiyatlar">Sembol → şu anki fiyat (simüle geçmiş bu fiyattan geriye doğru üretilir).</param>
    public static GecmisDoldurucu DosyaIle(string dosyaYolu, HttpClient http, string? finnhubAnahtari,
        IReadOnlyDictionary<string, decimal> guncelFiyatlar) =>
        new(BaglamAyarlari.SqliteDosyasi(dosyaYolu),
        [
            new TcmbGecmisKaynagi(http),
            // Mum ucu ücretsiz planda kapalı: 403 veritabanında hatırlanır, her açılışta yeniden denenmez.
            new FinnhubGecmisKaynagi(http, finnhubAnahtari, kapaliUclar: Servisler.VeritabaniKapaliUcKaydi.DosyaIle(dosyaYolu)),
            new SimuleGecmisKaynagi(guncelFiyatlar),
        ]);

    public async Task<DoldurmaRaporu> DoldurAsync(CancellationToken iptal = default)
    {
        var rapor = new DoldurmaRaporu();
        var bugun = DateOnly.FromDateTime(_zaman.GetUtcNow().UtcDateTime);
        var gunler = GunlukPencere.IsGunleri(bugun, _gunSayisi);

        using var baglam = new PortfolioSimContext(_ayarlar);
        var depo = new FiyatGecmisiDeposu(baglam);
        var varliklar = baglam.Varliklar.ToList();
        var kayitli = depo.GunlukKayitZamanlari(FiyatKaynaklari.GunlukZaman(gunler[0]));

        foreach (var kaynak in _kaynaklar)
        {
            var istekler = varliklar
                .Where(kaynak.Destekler)
                .Select(v => new EksikGunler(v, EksikGunleriBul(v, gunler, kayitli)))
                .Where(e => e.Gunler.Count > 0)
                .ToList();

            if (istekler.Count == 0)
                continue;   // bu kaynağın varlıkları tam: istek atılmaz

            var kayitlar = await kaynak.GetirAsync(istekler, rapor.Gunluk, iptal);
            try
            {
                depo.TopluEkle(kayitlar);
                rapor.Ekle(kayitlar);
            }
            catch (VeriKaydedilemediException ex)
            {
                rapor.Gunluk.Add($"{kaynak.Ad}: {kayitlar.Count} kayıt veritabanına yazılamadı ({ex.Message}).");
            }
        }

        return rapor;
    }

    private static List<DateOnly> EksikGunleriBul(Varlik varlik, IReadOnlyList<DateOnly> gunler,
        Dictionary<int, HashSet<DateTime>> kayitli)
    {
        var mevcut = kayitli.GetValueOrDefault(varlik.Id);
        return gunler.Where(g => mevcut is null || !mevcut.Contains(FiyatKaynaklari.GunlukZaman(g))).ToList();
    }
}
