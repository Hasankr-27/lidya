namespace PortfolioSim.Business.Servisler;

/// <summary>
/// Günlük fiyat geçmişinin kapsadığı günler: bugünden önceki son N iş günü (hafta içi).
/// Hem geçmiş doldurma ("hangi günler eksik?") hem saklama ("hangi günlük kayıtlar silinir?") aynı pencereyi
/// kullanır; böylece doldurulan bir gün ertesi açılışta silinip yeniden çekilmez.
/// Resmi tatiller bilinmez: o günler kaynakta yoksa atlanır.
/// </summary>
public static class GunlukPencere
{
    /// <summary>
    /// 60 iş günü (~3 ay): görünüm kartındaki 50 günlük hareketli ortalama için en az 50 günlük kapanış gerekir.
    /// </summary>
    public const int VarsayilanGunSayisi = 60;

    /// <summary>Bugünden (hariç) geriye doğru son <paramref name="gunSayisi"/> hafta içi gün, eskiden yeniye.</summary>
    public static IReadOnlyList<DateOnly> IsGunleri(DateOnly bugun, int gunSayisi = VarsayilanGunSayisi)
    {
        if (gunSayisi <= 0)
            throw new ArgumentOutOfRangeException(nameof(gunSayisi), "Gün sayısı sıfırdan büyük olmalı.");

        var gunler = new List<DateOnly>(gunSayisi);
        for (var gun = bugun.AddDays(-1); gunler.Count < gunSayisi; gun = gun.AddDays(-1))
        {
            if (gun.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                gunler.Add(gun);
        }
        gunler.Reverse();
        return gunler;
    }

    /// <summary>Pencerenin ilk gününün kayıt zamanı (UTC); bundan eski günlük kayıtlar pencere dışıdır.</summary>
    public static DateTime BaslangicZamani(DateOnly bugun, int gunSayisi = VarsayilanGunSayisi) =>
        Domain.Modeller.FiyatKaynaklari.GunlukZaman(IsGunleri(bugun, gunSayisi)[0]);
}
