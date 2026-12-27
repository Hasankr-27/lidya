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
        var ayarlar = OynaklikAyarlari.Varsayilan;   // 1 tur = 0,05 dk (3 sn, gerçek zaman), gün = 480 dk

        double carpan = Math.Sqrt(0.05 / 480.0);
        Assert.Equal(0.015 * carpan, (double)ayarlar.TurSapmasi(Piyasa.ABD), 6);
        Assert.Equal(0.025 * carpan, (double)ayarlar.TurSapmasi(Piyasa.BIST), 6);
        Assert.Equal(0.005 * carpan, (double)ayarlar.TurSapmasi(Piyasa.Doviz), 6);
    }

    [Fact]
    public void TurDakikasiDortKatinaCikinca_TurSapmasiIkiKatinaCikar()
    {
        var bes = OynaklikAyarlari.Varsayilan with { TurDakikasi = 5 };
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
        // Hızlı çalışsın diye 1 tur = 5 dk (günde 96 tur); sapma formülü her tur dakikasında aynı ölçeklenir.
        var ayarlar = OynaklikAyarlari.Varsayilan with { TurDakikasi = 5 };
        var simule = new SimuleFiyatSaglayici(seed: 11, ayarlar);
        string sembol = Temsilci[piyasa];
        int gunBasinaTur = (int)(ayarlar.IslemGunuDakikasi / ayarlar.TurDakikasi);   // 96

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
        int yariOmurTuru = (int)(ayarlar.GeriCekmeYariOmruDakika / ayarlar.TurDakikasi);   // 4800 tur × 3 sn = 4 saat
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

    [Fact]
    public void VarsayilanTurDakikasi_ZamanlayiciAraligindanTuretilir_GercekZaman()
    {
        // 3000 ms'lik tur = 0,05 dakika: uygulamada geçen 1 dakika, 1 dakikalık piyasa hareketidir.
        Assert.Equal(3000, OynaklikAyarlari.AkisTuruMilisaniye);
        Assert.Equal(0.05m, OynaklikAyarlari.GercekZamanliTurDakikasi);
        Assert.Equal(OynaklikAyarlari.AkisTuruMilisaniye / 60_000m, OynaklikAyarlari.Varsayilan.TurDakikasi);
        Assert.Equal(0.05m, new SimuleFiyatSaglayici().Ayarlar.TurDakikasi);
    }

    [Theory]
    [InlineData(null, "0.05")]       // tanımsız → varsayılan (gerçek zaman)
    [InlineData("", "0.05")]
    [InlineData("   ", "0.05")]
    [InlineData("abc", "0.05")]
    [InlineData("0", "0.05")]        // sıfır geçersiz
    [InlineData("0,0", "0.05")]
    [InlineData("-1", "0.05")]       // negatif geçersiz
    [InlineData("1000", "0.05")]     // bir işlem gününden (480 dk) uzun tur geçersiz
    [InlineData("480,5", "0.05")]
    [InlineData("1.000,5", "0.05")]  // binlik ayırıcı kabul edilmez
    [InlineData("0,05", "0.05")]     // Türkçe virgül
    [InlineData("0.05", "0.05")]     // nokta
    [InlineData(" 0,5 ", "0.5")]     // baş/son boşluk
    [InlineData("1,5", "1.5")]
    [InlineData("5", "5")]           // eski tam sayı değerleri çalışmaya devam eder
    [InlineData("15", "15")]
    [InlineData("480", "480")]
    public void TurDakikasi_OrtamDegiskenindenOkunur(string? deger, string beklenen)
    {
        var ayarlar = OynaklikAyarlari.OrtamdanOku(ad => ad == OynaklikAyarlari.TurDakikasiOrtamDegiskeni ? deger : null);

        Assert.Equal(decimal.Parse(beklenen, System.Globalization.CultureInfo.InvariantCulture), ayarlar.TurDakikasi);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void TurDakikasi_KulturdenBagimsizOkunur(string kultur)
    {
        // Ondalık ayırıcısı virgül (tr, de) ya da nokta (en) olan sistemlerde aynı sonuç: 0,05 ve 0.05 ikisi de 0,05.
        var onceki = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(kultur);
            foreach (var deger in new[] { "0,05", "0.05" })
                Assert.Equal(0.05m, OynaklikAyarlari.OrtamdanOku(_ => deger).TurDakikasi);
            Assert.Equal(12.5m, OynaklikAyarlari.OrtamdanOku(_ => "12,5").TurDakikasi);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = onceki;
        }
    }

    [Fact]
    public void GercekZamanliTur_SapmaVeGeriCekmeKucukAdimlaraBolunur()
    {
        // 0,05 dk'lık tur, 5 dk'lık turun 100'de biri: sapma √100 = 10 kat, geri çekme ~100 kat küçük.
        var gercek = OynaklikAyarlari.Varsayilan;
        var bes = gercek with { TurDakikasi = 5 };

        Assert.Equal((double)bes.TurSapmasi(Piyasa.BIST) / 10, (double)gercek.TurSapmasi(Piyasa.BIST), 8);
        Assert.Equal((double)bes.TurGeriCekmeOrani / 100, (double)gercek.TurGeriCekmeOrani, 4);
        // 9600 tur (8 saat × 3 sn) bir işlem günüdür: toplam varyans günlük varyansa eşit.
        double gunlukVaryans = 9600 * Math.Pow((double)gercek.TurSapmasi(Piyasa.ABD), 2);
        Assert.Equal(0.015 * 0.015, gunlukVaryans, 8);
    }

    [Fact]
    public void GecersizAyar_Reddedilir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new SimuleFiyatSaglayici(ayarlar: OynaklikAyarlari.Varsayilan with { TurDakikasi = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new SimuleFiyatSaglayici(ayarlar: OynaklikAyarlari.Varsayilan with { TurDakikasi = -0.05m }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new SimuleFiyatSaglayici(ayarlar: OynaklikAyarlari.Varsayilan with { Bantlar = new Dictionary<Piyasa, decimal> { [Piyasa.ABD] = 0.05m } }));
    }
}
