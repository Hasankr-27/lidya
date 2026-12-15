using Microsoft.Data.Sqlite;
using Lidya.Business.Fiyat;
using Lidya.Business.Gunluk;
using Lidya.Business.Servisler;
using Lidya.Data.Depolar;
using Lidya.Domain.Enums;
using Lidya.Domain.Modeller;

namespace Lidya.Tests;

/// <summary>
/// baslangic-fiyatlari.json: BIST başlangıç fiyatları dosyadan okunur, referans ve ±bant bu fiyata göre kurulur,
/// büyük sıçrama aykırı fiyat sanılmaz, eski seviyedeki fiyat geçmişi (yedek alındıktan sonra) temizlenir.
/// </summary>
public class BaslangicFiyatlariTestleri : IDisposable
{
    private sealed class BellekGunlugu : IUygulamaGunlugu
    {
        public List<string> Satirlar { get; } = new();
        public void Yaz(string kaynak, string mesaj) => Satirlar.Add($"[{kaynak}] {mesaj}");
    }

    private const string OrnekJson = """
        {
          "guncellemeTarihi": "2026-12-15",
          "kaynak": "Midas",
          "fiyatlar": { "ASELS": 349.00, "BIMAS": 395.00, "GARAN": 137.00, "THYAO": 337.00, "EREGL": 30.00 }
        }
        """;

    private static readonly DateTime T0 = new(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);
    private readonly string _klasor = Directory.CreateTempSubdirectory("lidya-baslangic-").FullName;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_klasor, recursive: true);
    }

    private string DosyaYaz(string icerik)
    {
        string yol = Path.Combine(_klasor, BaslangicFiyatlariDosyasi.DosyaAdi);
        File.WriteAllText(yol, icerik);
        return yol;
    }

    private static Varlik Bist(string sembol) => new(sembol, sembol, VarlikTuru.Hisse, Piyasa.BIST, ParaBirimi.TRY);

    // ---- Dosyayı okuma ----

    [Fact]
    public void GecerliDosya_BistFiyatlariDosyadan_DigerleriGomuluDegerden()
    {
        var sonuc = BaslangicFiyatlariDosyasi.Oku(DosyaYaz(OrnekJson));

        Assert.Equal(349.00m, sonuc.Fiyatlar["ASELS"]);
        Assert.Equal(137.00m, sonuc.Fiyatlar["GARAN"]);
        Assert.Equal(5, sonuc.DosyadanGelenler.Count);
        Assert.Equal(SimuleFiyatSaglayici.OrnekBaslangicFiyatlari["AAPL"], sonuc.Fiyatlar["AAPL"]);
        Assert.Equal(SimuleFiyatSaglayici.OrnekBaslangicFiyatlari["USDTRY"], sonuc.Fiyatlar["USDTRY"]);
        Assert.Equal("Midas", sonuc.Kaynak);
        Assert.Equal(new DateOnly(2026, 12, 15), sonuc.GuncellemeTarihi);
    }

    [Fact]
    public void GecerliDosya_BasariliOkumaGunlugeYazilir_YolVeFiyatlarla()
    {
        var gunluk = new BellekGunlugu();
        string yol = DosyaYaz(OrnekJson);

        BaslangicFiyatlariDosyasi.Oku(yol, gunluk);

        string satir = Assert.Single(gunluk.Satirlar, s => s.Contains("okundu"));
        Assert.Contains(yol, satir);
        Assert.Contains("kaynak: Midas", satir);
        Assert.Contains("tarih: 2026-12-15", satir);
        Assert.Contains("ASELS 349.00", satir);
        Assert.Contains("THYAO 337.00", satir);
    }

    [Fact]
    public void DosyaYok_GomuluDegerlereDuser_VeGunlugeYazar()
    {
        var gunluk = new BellekGunlugu();
        var sonuc = BaslangicFiyatlariDosyasi.Oku(Path.Combine(_klasor, "yok.json"), gunluk);

        Assert.Equal(SimuleFiyatSaglayici.OrnekBaslangicFiyatlari["ASELS"], sonuc.Fiyatlar["ASELS"]);
        Assert.Empty(sonuc.DosyadanGelenler);
        Assert.Contains(gunluk.Satirlar, s => s.Contains("bulunamadı"));
    }

    [Theory]
    [InlineData("{ bozuk json")]
    [InlineData("{ \"kaynak\": \"Midas\" }")]          // "fiyatlar" yok
    [InlineData("[1, 2, 3]")]
    public void BozukDosya_GomuluDegerlereDuser_VeGunlugeYazar(string icerik)
    {
        var gunluk = new BellekGunlugu();
        var sonuc = BaslangicFiyatlariDosyasi.Oku(DosyaYaz(icerik), gunluk);

        Assert.Equal(SimuleFiyatSaglayici.OrnekBaslangicFiyatlari["GARAN"], sonuc.Fiyatlar["GARAN"]);
        Assert.Empty(sonuc.DosyadanGelenler);
        Assert.Contains(gunluk.Satirlar, s => s.Contains("okunamadı"));
    }

    [Fact]
    public void BistDisiVeGecersizSatirlar_Atlanir_EksikHisseGomuluDegerle()
    {
        var gunluk = new BellekGunlugu();
        var sonuc = BaslangicFiyatlariDosyasi.Oku(DosyaYaz(
            """{ "fiyatlar": { "ASELS": 349, "AAPL": 999, "GARAN": -5, "XYZ": 10, "thyao": 337 } }"""), gunluk);

        Assert.Equal(["ASELS", "THYAO"], sonuc.DosyadanGelenler.Keys.Order().ToList());
        Assert.Equal(SimuleFiyatSaglayici.OrnekBaslangicFiyatlari["AAPL"], sonuc.Fiyatlar["AAPL"]);   // ABD hissesi dosyadan değişmez
        Assert.Equal(SimuleFiyatSaglayici.OrnekBaslangicFiyatlari["GARAN"], sonuc.Fiyatlar["GARAN"]);
        Assert.Contains(gunluk.Satirlar, s => s.Contains("AAPL: BIST hissesi değil"));
        Assert.Contains(gunluk.Satirlar, s => s.Contains("GARAN: geçersiz fiyat"));
        Assert.Contains(gunluk.Satirlar, s => s.Contains("EREGL: dosyada yok"));
    }

    // ---- Referans ve bant ----

    [Fact]
    public void Simulasyon_DosyadakiFiyattanBaslar_BantBuFiyataGoreHesaplanir()
    {
        var baslangic = BaslangicFiyatlariDosyasi.Oku(DosyaYaz(OrnekJson));
        var piyasa = new SimuleFiyatSaglayici(seed: 3, baslangicFiyatlari: baslangic.Fiyatlar);
        decimal bant = piyasa.Ayarlar.Bantlar[Piyasa.BIST];

        Assert.Equal(349m, piyasa.MevcutFiyat("ASELS"));
        Assert.Equal(349m, piyasa.ReferansFiyat("ASELS"));
        for (int i = 0; i < 5000; i++)
        {
            piyasa.AdimIlerle();
            decimal fiyat = piyasa.MevcutFiyat("ASELS");
            Assert.InRange(fiyat, 349m * (1 - bant), 349m * (1 + bant));
        }
    }

    // ---- Referans sıfırlaması: aykırı filtre + geçmiş temizliği ----

    [Fact]
    public async Task AykiriFiltre_BaslangicFiyatiniReddetmez()
    {
        var baslangic = BaslangicFiyatlariDosyasi.Oku(DosyaYaz(OrnekJson));
        var piyasa = new SimuleFiyatSaglayici(seed: 1, baslangicFiyatlari: baslangic.Fiyatlar);
        var filtre = new AykiriFiyatFiltresi();
        var fiyatlar = new BilesikFiyatSaglayici(piyasa, filtre);

        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var asels = Bist("ASELS");
        baglam.Varliklar.Add(asels);
        baglam.SaveChanges();
        var servis = new FiyatGecmisiServisi(new FiyatGecmisiDeposu(baglam));
        servis.KaydetGerekirse([(asels, 62.58m, "Test")], T0);
        servis.FiltreyiBesle(filtre);   // açılıştaki gibi: filtre eski fiyatı (62,58) bilir

        servis.BaslangicFiyatlariniUygula(baslangic.DosyadanGelenler, 0.05m, Path.Combine(_klasor, "yedek.db"), filtre);

        Assert.Equal(349m, await fiyatlar.GuncelFiyatAlAsync(asels));   // 62,58'e kilitlenmedi
        Assert.Empty(fiyatlar.Uyarilar);
        // Fiyat geçmişi de yeni fiyatı ilk denemede kaydeder.
        Assert.Single(servis.KaydetGerekirse([(asels, 349m, "Test")], T0.AddMinutes(5)));
    }

    [Fact]
    public void BelirginFark_GecmisYedeklenipSilinir_YakinFiyatVePozisyonlarKorunur()
    {
        using var vt = new BellekVeriTabani();
        using var baglam = vt.YeniBaglam();
        var asels = Bist("ASELS");
        var thyao = Bist("THYAO");
        var garan = Bist("GARAN");
        baglam.Varliklar.AddRange(asels, thyao, garan);
        var hesap = Ornek.TryHesap(10_000m);
        baglam.Hesaplar.Add(hesap);
        var pozisyon = new Pozisyon(hesap, garan);
        pozisyon.Arttir(10, 1189.44m);
        baglam.Pozisyonlar.Add(pozisyon);
        baglam.FiyatGecmisi.AddRange(
            new FiyatKaydi(asels, 61.43m, T0, FiyatKaydiTuru.Dakikalik, "Test"),
            new FiyatKaydi(asels, 60.72m, T0.AddDays(-1), FiyatKaydiTuru.Gunluk, "Simüle geçmiş"),
            new FiyatKaydi(thyao, 335m, T0, FiyatKaydiTuru.Dakikalik, "Test"),              // 337'ye %0,6 uzak: kalır
            new FiyatKaydi(garan, 119.11m, T0, FiyatKaydiTuru.Dakikalik, "Test"));
        baglam.SaveChanges();

        var gunluk = new BellekGunlugu();
        var servis = new FiyatGecmisiServisi(new FiyatGecmisiDeposu(baglam), gunluk: gunluk);
        string yedek = Path.Combine(_klasor, "portfoysim.db.yedek");
        var dosyadan = new Dictionary<string, decimal> { ["ASELS"] = 349m, ["THYAO"] = 337m, ["GARAN"] = 137m };

        var sonuc = servis.BaslangicFiyatlariniUygula(dosyadan, 0.05m, yedek);

        Assert.Equal(["ASELS", "GARAN"], sonuc.Temizlenenler.Order().ToList());
        Assert.Equal(3, sonuc.SilinenKayit);
        Assert.Equal(yedek, sonuc.YedekYolu);
        Assert.Equal(["THYAO"], baglam.FiyatGecmisi.Select(f => f.Varlik.Sembol).ToList());

        // Yedek silmeden ÖNCEKİ hali içerir.
        using (var yedekBaglanti = new SqliteConnection($"Data Source={yedek};Pooling=False"))
        {
            yedekBaglanti.Open();
            using var komut = yedekBaglanti.CreateCommand();
            komut.CommandText = "SELECT COUNT(*) FROM FiyatGecmisi";
            Assert.Equal(4L, komut.ExecuteScalar());
        }

        // Pozisyon olduğu gibi duruyor.
        var kalan = Assert.Single(baglam.Pozisyonlar.ToList());
        Assert.Equal(10m, kalan.Adet);
        Assert.Equal(118.944m, kalan.OrtalamaMaliyet);

        // İkinci çalıştırma: silinecek bir şey yok, yedek de alınmaz.
        var ikinci = servis.BaslangicFiyatlariniUygula(dosyadan, 0.05m, Path.Combine(_klasor, "ikinci.yedek"));
        Assert.Empty(ikinci.Temizlenenler);
        Assert.Null(ikinci.YedekYolu);
        Assert.False(File.Exists(Path.Combine(_klasor, "ikinci.yedek")));
    }
}
