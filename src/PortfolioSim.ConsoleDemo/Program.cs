using System.Text;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Business.Motor;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

Console.OutputEncoding = Encoding.UTF8;

Console.WriteLine("=== PortfolioSim demo (veritabanı ile) ===");
Console.WriteLine("Bu bir simülasyondur, gerçek alım-satım yapılmaz. Yatırım tavsiyesi değildir.\n");

const string demoHesapAdi = "Demo Hesap";

// Simüle piyasa ve kurlar. Fiyatlar her çalıştırmada aynı örnek değerlerden başlar (seed sabit);
// veritabanında saklanan şey hesap, pozisyon, emir ve işlemlerdir.
var piyasa = new SimuleFiyatSaglayici(seed: 7, oynaklik: 0.02m);
var kurServisi = new SimuleKurServisi(piyasa);
var fiyatlar = new BilesikFiyatSaglayici(piyasa);   // gerçek API'ler ileride SaglayiciKaydet ile bağlanacak
var motor = new EmirMotoru(fiyatlar, kurServisi, komisyonOrani: 0.001m);
var hesaplayici = new PortfoyHesaplayici(fiyatlar, kurServisi);

int hesapId;

try
{
    // ---- 1. açılış: veritabanını hazırla, hesap yoksa oluştur, emir ver ve işle ----
    using (var oturum = PortfoySimOturumu.DosyaIleAc(motor))
    {
        var hesap = oturum.Hesaplar.Listele().FirstOrDefault(h => h.Ad == demoHesapAdi);

        if (hesap is null)
        {
            Console.WriteLine("İlk çalıştırma: hesap oluşturuluyor ve 100.000 TRY yatırılıyor.");
            hesap = oturum.Hesaplar.Olustur(demoHesapAdi);   // varsayılan para birimi TRY
            oturum.Hesaplar.ParaYatir(hesap.Id, 100_000m);

            var thyao = oturum.Varliklar.SembolIleGetir("THYAO");
            var aapl = oturum.Varliklar.SembolIleGetir("AAPL");
            decimal aaplFiyat = await fiyatlar.GuncelFiyatAlAsync(aapl);
            decimal limit = Math.Round(aaplFiyat * 0.97m, 2);   // mevcut fiyatın %3 altı

            oturum.Emirler.EmirVer(new PiyasaEmri(hesap, thyao, EmirYonu.Al, adet: 50));
            oturum.Emirler.EmirVer(new LimitEmri(hesap, aapl, EmirYonu.Al, adet: 5, limitFiyati: limit));
            Console.WriteLine($"Emirler verildi: 50 THYAO piyasa alışı, 5 AAPL limit alışı @ {limit:N2} USD (şu an {aaplFiyat:N2}).\n");
        }
        else
        {
            Console.WriteLine($"'{demoHesapAdi}' veritabanında bulundu (önceki çalıştırmadan). Bakiye: {hesap.Bakiye:N2} {hesap.ParaBirimi}");
            Console.WriteLine("Baştan başlamak için portfoysim.db dosyasını silebilirsiniz.\n");
        }

        hesapId = hesap.Id;

        // Bekleyen emir kalmayana kadar (en fazla 500 adım) piyasayı ilerlet ve emirleri işle.
        for (int adim = 1; adim <= 500 && oturum.Emirler.BekleyenleriListele().Count > 0; adim++)
        {
            piyasa.AdimIlerle();
            foreach (var sonuc in await oturum.Emirler.BekleyenleriIsleAsync())
            {
                if (sonuc.Durum == IsleyisDurumu.Bekliyor)
                    continue;   // sadece bir şey olan emirleri yazdır

                string ayrinti = sonuc.Islem is { } islem
                    ? $"{islem.Adet} adet @ {islem.Fiyat:N2} {islem.Varlik.ParaBirimi} = {islem.Tutar:N2} TRY (komisyon {islem.Komisyon:N2})"
                    : sonuc.HataMesaji ?? "";
                Console.WriteLine($"  Adım {adim,3}: {sonuc.Emir.Varlik.Sembol} {sonuc.Emir.Yon} → {sonuc.Durum}. {ayrinti}");
            }
        }

        await PortfoyuYazdir(oturum, "1. açılış sonunda");
    }   // oturum kapandı: bağlantı serbest, bellekteki her şey gitti

    // ---- 2. açılış: "uygulamayı kapatıp tekrar açtık" — her şey veritabanından okunur ----
    Console.WriteLine("\n... uygulama kapatıldı ve yeniden açıldı ...");
    using (var oturum = PortfoySimOturumu.DosyaIleAc(motor))
    {
        await PortfoyuYazdir(oturum, "2. açılış, veritabanından okundu");

        Console.WriteLine("\nSon işlemler (yerel saat):");
        foreach (var islem in oturum.Islemler.HesabinIslemleri(hesapId).Take(5))
            Console.WriteLine($"  {islem.Zaman.ToLocalTime():dd.MM.yyyy HH:mm:ss}  {islem.Varlik.Sembol,-6} {islem.Yon} {islem.Adet} adet, {islem.NetTutar:N2} TRY");
    }
}
catch (PortfoySimException ex)
{
    // Uygulamanın kendi hataları kullanıcıya anlamlı mesajla gösterilir.
    Console.WriteLine($"Hata: {ex.Message}");
}

foreach (var uyari in fiyatlar.Uyarilar)
    Console.WriteLine($"Uyarı: {uyari}");

// Portföy özetini hesap para biriminde yazdırır.
async Task PortfoyuYazdir(PortfoySimOturumu oturum, string baslik)
{
    var hesap = oturum.Hesaplar.Getir(hesapId);
    var ozet = await hesaplayici.HesaplaAsync(hesap);

    Console.WriteLine($"\n--- Portföy: {hesap.Ad} ({ozet.ParaBirimi}) — {baslik} ---");
    foreach (var p in ozet.Pozisyonlar)
        Console.WriteLine(
            $"{p.Sembol,-6} {p.Adet,6} adet | fiyat {p.GuncelFiyat,9:N2} {p.FiyatParaBirimi} | " +
            $"değer {p.GuncelDeger,12:N2} | K/Z {p.KarZarar,10:N2} (%{p.KarZararYuzdesi:N2})");
    Console.WriteLine($"Nakit           : {ozet.Nakit,12:N2}");
    Console.WriteLine($"Pozisyon değeri : {ozet.ToplamPozisyonDegeri,12:N2}");
    Console.WriteLine($"Toplam değer    : {ozet.ToplamDeger,12:N2}");
    Console.WriteLine($"Toplam K/Z      : {ozet.ToplamKarZarar,12:N2}");
}
