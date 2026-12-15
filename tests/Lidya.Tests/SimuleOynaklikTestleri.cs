using Lidya.Business.Fiyat;
using Lidya.Business.Gunluk;
using Lidya.Domain.Enums;

namespace Lidya.Tests;

/// <summary>
/// Simüle fiyat hareketinin gerçekçiliği:
///   - tur sapması günlük sapmadan √(tur dakikası / gün dakikası) ile türetilir;
///   - binlerce turda ölçülen günlük değişimler piyasanın gerçek oynaklığına yakındır (ABD ~%1,5, BIST ~%2,5, döviz ~%0,5);
///   - fiyat referansa doğru geri çekilir ve ±bant dışına çıkamaz; sınıra dayanınca günlüğe yazılır;
///   - demo hızı tek turu büyüterek değil, tur dakikasıyla verilir.
/// </summary>
public class SimuleOynaklikTestleri
{
    private sealed class BellekGunlugu : IUygulamaGunlugu
    {
        public List<string> Satirlar { get; } = new();
        public void Yaz(string kaynak, string mesaj) => Satirlar.Add($"[{kaynak}] {mesaj}");
    }

    private static readonly Dictionary<Piyasa, string> Temsilci = new()
    {
        [Piyasa.ABD] = "AAPL",
        [Piyasa.BIST] = "THYAO",
        [Piyasa.Doviz] = "USDTRY",
    };

    [Fact]
    public void TurSapmasi_GunlukSapmadanKarekokleTuretilir()
    {
        var ayarlar = OynaklikAyarlari.Varsayilan;   // 1 tur = 5 dk, gün = 480 dk

        double carpan = Math.Sqrt(5.0 / 480.0);
        Assert.Equal(0.015 * carpan, (double)ayarlar.TurSapmasi(Piyasa.ABD), 6);
        Assert.Equal(0.025 * carpan, (double)ayarlar.TurSapmasi(Piyasa.BIST), 6);
        Assert.Equal(0.005 * carpan, (double)ayarlar.TurSapmasi(Piyasa.Doviz), 6);
    }

    [Fact]
    public void TurDakikasiDortKatinaCikinca_TurSapmasiIkiKatinaCikar()
    {
        var bes = OynaklikAyarlari.Varsayilan;
        var yirmi = bes with { TurDakikasi = 20 };

        Assert.Equal((double)bes.TurSapmasi(Piyasa.ABD) * 2, (double)yirmi.TurSapmasi(Piyasa.ABD), 6);
        Assert.True(yirmi.TurGeriCekmeOrani > bes.TurGeriCekmeOrani);   // geri çekme de piyasa zamanıyla ölçeklenir
    }

    [Theory]
    [InlineData(Piyasa.ABD, 0.015)]
    [InlineData(Piyasa.BIST, 0.025)]
    [InlineData(Piyasa.Doviz, 0.005)]
    public void UzunAkista_GunlukDegisimlerGercekciAraliktaKalir(Piyasa piyasa, double gunlukSapma)
    {
        var simule = new SimuleFiyatSaglayici(seed: 11);
        string sembol = Temsilci[piyasa];
        int gunBasinaTur = OynaklikAyarlari.Varsayilan.IslemGunuDakikasi / OynaklikAyarlari.Varsayilan.TurDakikasi;   // 96

        var gunlukDegisimler = new List<double>();
        decimal oncekiKapanis = simule.MevcutFiyat(sembol);
        for (int gun = 0; gun < 300; gun++)
        {
            for (int tur = 0; tur < gunBasinaTur; tur++)
                simule.AdimIlerle();
            decimal kapanis = simule.MevcutFiyat(sembol);
            gunlukDegisimler.Add((double)((kapanis - oncekiKapanis) / oncekiKapanis));
            oncekiKapanis = kapanis;
        }

        double ortalama = gunlukDegisimler.Average();
        double sapma = Math.Sqrt(gunlukDegisimler.Sum(d => (d - ortalama) * (d - ortalama)) / gunlukDegisimler.Count);

        // Geri çekme günlük sapmayı biraz azaltır; ölçülen değer hedefin %50–%115'i arasında olmalı.
        Assert.InRange(sapma, gunlukSapma * 0.5, gunlukSapma * 1.15);
        // Hiçbir gün iki bant genişliğinden fazla oynayamaz (eski hatada %40'lara çıkıyordu).
        double bant = (double)OynaklikAyarlari.Varsayilan.Bantlar[piyasa];
        Assert.All(gunlukDegisimler, d => Assert.InRange(Math.Abs(d), 0, 2 * bant / (1 - bant)));
    }

    [Fact]
    public void FiyatReferansaDogruGeriCekilir_YariOmurdeUzaklikYariyaIner()
    {
        // Oynaklık neredeyse sıfır: yalnızca geri çekme etkisi görülsün.
        var ayarlar = OynaklikAyarlari.Varsayilan with
        {
            GunlukSapmalar = new Dictionary<Piyasa, decimal> { [Piyasa.ABD] = 0.000001m, [Piyasa.BIST] = 0.000001m, [Piyasa.Doviz] = 0.000001m },
        };
        var simule = new SimuleFiyatSaglayici(seed: 1, ayarlar, new Dictionary<string, decimal> { ["AAPL"] = 100m });

        simule.ReferansBelirle("AAPL", 104m);   // fiyat 100'de kaldı, referans 104
        int yariOmurTuru = ayarlar.GeriCekmeYariOmruDakika / ayarlar.TurDakikasi;   // 48 tur = 4 saat
        for (int i = 0; i < yariOmurTuru; i++)
            simule.AdimIlerle();

        Assert.InRange(simule.MevcutFiyat("AAPL"), 101.95m, 102.05m);   // 4 birimlik uzaklık ~2'ye indi
    }

    [Theory]
    [InlineData("AAPL", 0.05)]
    [InlineData("THYAO", 0.05)]
    [InlineData("USDTRY", 0.02)]
    public void FiyatBandDisinaCikamaz_SinirdaSabitlenirVeGunlugeYazilir(string sembol, double bant)
    {
        // Abartılı oynaklık (%90 günlük, 1 tur = 1 gün): bant olmasa fiyat birkaç turda çok uzaklaşırdı.
        var ayarlar = OynaklikAyarlari.Varsayilan with
        {
            TurDakikasi = 480,
            GunlukSapmalar = new Dictionary<Piyasa, decimal> { [Piyasa.ABD] = 0.9m, [Piyasa.BIST] = 0.9m, [Piyasa.Doviz] = 0.9m },
        };
        var gunluk = new BellekGunlugu();
        var simule = new SimuleFiyatSaglayici(seed: 5, ayarlar, gunluk: gunluk);
        decimal referans = simule.ReferansFiyat(sembol);

        for (int i = 0; i < 200; i++)
        {
            simule.AdimIlerle();
            Assert.InRange(simule.MevcutFiyat(sembol), referans * (1 - (decimal)bant), referans * (1 + (decimal)bant));
        }

        Assert.Contains(simule.BantOlaylari, o => o.Contains($"{sembol}: simüle fiyat referansın"));
        Assert.Contains(gunluk.Satirlar, s => s.StartsWith("[Simülasyon]") && s.Contains(sembol) && s.Contains("bant sınırına sabitlendi"));
        // Sınırda kalınan her turda değil, sınıra her yeni dayanışta yazılır.
        Assert.True(simule.BantOlaylari.Count(o => o.Contains($" {sembol}:")) < 200);
    }

    [Fact]
    public void FiyatSabitle_ReferansiDaTasir()
    {
        var simule = new SimuleFiyatSaglayici(seed: 1);   // örnek başlangıç USDTRY = 41

        simule.FiyatSabitle("USDTRY", 42.5m);

        Assert.Equal(42.5m, simule.ReferansFiyat("USDTRY"));
        for (int i = 0; i < 500; i++)
            simule.AdimIlerle();
        Assert.InRange(simule.MevcutFiyat("USDTRY"), 42.5m * 0.98m, 42.5m * 1.02m);   // döviz bandı ±%2, eski 41 değil
    }

    [Theory]
    [InlineData(null, 5)]
    [InlineData("", 5)]
    [InlineData("abc", 5)]
    [InlineData("0", 5)]
    [InlineData("15", 15)]
    [InlineData("1000", 5)]
    public void TurDakikasi_OrtamDegiskenindenOkunur(string? deger, int beklenen)
    {
        var ayarlar = OynaklikAyarlari.OrtamdanOku(ad => ad == OynaklikAyarlari.TurDakikasiOrtamDegiskeni ? deger : null);

        Assert.Equal(beklenen, ayarlar.TurDakikasi);
    }

    [Fact]
    public void GecersizAyar_Reddedilir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new SimuleFiyatSaglayici(ayarlar: OynaklikAyarlari.Varsayilan with { TurDakikasi = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new SimuleFiyatSaglayici(ayarlar: OynaklikAyarlari.Varsayilan with { Bantlar = new Dictionary<Piyasa, decimal> { [Piyasa.ABD] = 0.05m } }));
    }
}
