using Microsoft.EntityFrameworkCore;
using PortfolioSim.Domain.Exceptions;

namespace PortfolioSim.Data.Baglam;

/// <summary>
/// Birlikte yapılması gereken değişiklikleri TEK bir veritabanı işleminde (transaction) yazar:
/// ya hepsi kaydedilir ya hiçbiri. Örneğin emir gerçekleşince emir durumu, bakiye, pozisyon ve
/// işlem kaydı birlikte yazılır; yarım kalmış durum oluşmaz.
/// </summary>
public class KayitBirimi
{
    private readonly PortfolioSimContext _baglam;

    public KayitBirimi(PortfolioSimContext baglam)
    {
        _baglam = baglam;
    }

    /// <param name="degisiklikler">Bellekte yapılacak değişiklikler (ekle, sil, bakiye güncelle...). Boş olabilir.</param>
    public void TekSeferdeKaydet(Action? degisiklikler = null)
    {
        using var veritabaniIslemi = _baglam.Database.BeginTransaction();

        // Hata olursa Commit çağrılmaz; "using" bloğu bitince işlem otomatik geri alınır (rollback).
        degisiklikler?.Invoke();

        try
        {
            _baglam.SaveChanges();
            veritabaniIslemi.Commit();
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
        {
            // DbUpdateException: veritabanı yazmayı reddetti (örn. ilişki kuralı).
            // InvalidOperationException: EF kaydetmeden önce tutarsızlık gördü (örn. silinen kayda bağlı izlenen nesne).
            // Veritabanı değişmedi ama EF'nin bellekteki takibi yarım kaldı; temizliyoruz ki
            // sonraki işlemler kayıtları veritabanından yeniden okusun.
            _baglam.ChangeTracker.Clear();
            throw new VeriKaydedilemediException($"Değişiklikler kaydedilemedi: {ex.InnerException?.Message ?? ex.Message}", ex);
        }
    }
}
