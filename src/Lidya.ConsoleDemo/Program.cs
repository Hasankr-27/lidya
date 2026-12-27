using System.Text;
using Lidya.Business.Fiyat;
using Lidya.Business.Kur;
using Lidya.Business.Motor;
using Lidya.Business.Portfoy;
using Lidya.Business.Servisler;
using Lidya.Domain.Emirler;
using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;

Console.OutputEncoding = Encoding.UTF8;

// Tek seferlik bakım: fiyat geçmişindeki bozuk (tek tick'lik aykırı) dakikalık kayıtları siler, sonra çıkar.
//   dotnet run --project src/Lidya.ConsoleDemo -- --aykiri-temizle [veritabanı yolu]
// Yol verilmezse çalışma klasöründeki portfoysim.db. Arayüzün veritabanı exe'nin yanındadır
// (Lidya.UI/bin/Debug/net10.0-windows/portfoysim.db); çalıştırmadan önce arayüzü kapatın.
if (args.Length > 0 && args[0] == "--aykiri-temizle")
{
    string yol = args.Length > 1 ? args[1] : Lidya.Data.Baglam.BaglamAyarlari.VarsayilanDosya;
    if (!File.Exists(yol))
    {
        Console.WriteLine($"Veritabanı bulunamadı: {yol}");
        Environment.ExitCode = 1;
        return;
    }
    var ayarlar = AykiriFiyatAyarlari.OrtamdanOku();
    var bakimMotoru = new EmirMotoru(new SimuleFiyatSaglayici(), new SabitKurServisi(new Dictionary<ParaBirimi, decimal>()), komisyonOrani: 0m);   // bakımda emir işlenmez
    using var bakimOturumu = LidyaOturumu.DosyaIleAc(bakimMotoru, yol, aykiriAyarlar: ayarlar);
    var silinenler = bakimOturumu.FiyatGecmisi.AykiriKayitlariTemizle();
    Console.WriteLine($"Aykırı kayıt bakımı (eşik %{ayarlar.EsikOrani * 100:0.#}): {silinenler.Count} kayıt silindi.");
    foreach (var k in silinenler)
        Console.WriteLine($"  {k.Varlik?.Sembol,-7} {k.Zaman:yyyy-MM-dd HH:mm:ss} UTC  {k.Fiyat,12}  ({k.Kaynak})");
    return;
}

Console.WriteLine("=== Lidya demo (veritabanı ile) ===");
Console.WriteLine("Bu bir simülasyondur, gerçek alım-satım yapılmaz. Yatırım tavsiyesi değildir.\n");

const string demoHesapAdi = "Demo Hesap";

// Veri kaynakları:
// - Döviz (USDTRY...): TCMB günlük resmi kuru + simüle gün içi hareket.
// - ABD hisseleri: FINNHUB_API_KEY tanımlıysa Finnhub fiyatı + simüle gün içi hareket, değilse simülasyon.
// - BIST hisseleri: tamamen simülasyon (her çalıştırmada aynı örnek değerlerden başlar, seed sabit).
// - Kur çevirisi (örn. AAPL USD → TRY hesap): önce TCMB kuru, alınamazsa simülasyon.
// Kurulum Business katmanındaki VeriKaynaklari sınıfında; arayüz de aynısını kullanır.
using var http = HttpIstemcisi.Olustur();   // tek, paylaşılan istemci; yanıt boyutu sınırlı
// Konsol demosu hızlı aksın diye bir tur 30 dakikalık piyasa zamanı sayılır (arayüzde varsayılan gerçek zaman, 3 sn); sapma ona göre ölçeklenir.
var piyasa = new SimuleFiyatSaglayici(seed: 7, ayarlar: OynaklikAyarlari.Varsayilan with { TurDakikasi = 30 });
var kaynaklar = VeriKaynaklari.Kur(http, piyasa, VeritabaniKurOnbellegi.DosyaIle(), FinnhubFiyatSaglayici.AnahtariOku(),
    kapaliUclar: VeritabaniKapaliUcKaydi.DosyaIle());
var gunlukKur = kaynaklar.GunlukKur;     // TCMB: açılışta bir istek, sonra saatte bir tazelenir
var kurServisi = kaynaklar.KurServisi;
var fiyatlar = kaynaklar.Fiyatlar;
var motor = new EmirMotoru(fiyatlar, kurServisi, komisyonOrani: 0.001m);
var hesaplayici = new PortfoyHesaplayici(fiyatlar, kurServisi);

int hesapId;

try
{
    // ---- 1. açılış: veritabanını hazırla, hesap yoksa oluştur, emir ver ve işle ----
    using (var oturum = LidyaOturumu.DosyaIleAc(motor))
    {
        // Günlük kurları yükle (veritabanı açıldıktan sonra, çünkü önbellek tablosu orada).
        try
        {
            var kurlar = await gunlukKur.KurlariGetirAsync();
            Console.WriteLine($"Günlük referans kurları ({kurlar.Kaynak}, {kurlar.KurTarihi:dd.MM.yyyy}): " +
                string.Join(", ", kurlar.TlKarsiliklari.Select(k => $"{k.Key} {k.Value:N4}")));
            Console.WriteLine("Not: Bunlar anlık değil günlük kurlardır; döviz fiyatları gün içinde bu kurun etrafında simüle edilir.\n");
        }
        catch (KurBulunamadiException ex)
        {
            Console.WriteLine($"Gerçek kur alınamadı, döviz ve çeviriler simülasyondan gelecek: {ex.Message}\n");
        }

        // Döviz örneği: ilk fiyat isteği simülasyonu günlük kura sabitler; sonraki adımlar bunun etrafında dalgalanır.
        var usdTry = oturum.Varliklar.SembolIleGetir("USDTRY");
        decimal usdTryBaslangic = await fiyatlar.GuncelFiyatAlAsync(usdTry);

        var hesap = oturum.Hesaplar.Listele().FirstOrDefault(h => h.Ad == demoHesapAdi);

        if (hesap is null)
        {
            Console.WriteLine("İlk çalıştırma: hesap oluşturuluyor ve 100.000 TRY yatırılıyor.");
            hesap = oturum.Hesaplar.Olustur(demoHesapAdi);   // varsayılan para birimi TRY
            oturum.Hesaplar.ParaYatir(hesap.Id, 100_000m);

            var thyao = oturum.Varliklar.SembolIleGetir("THYAO");
            var aapl = oturum.Varliklar.SembolIleGetir("AAPL");
            decimal aaplFiyat = await fiyatlar.GuncelFiyatAlAsync(aapl);
            decimal limit = Math.Round(aaplFiyat * 0.99m, 2);   // mevcut fiyatın %1 altı (günlük oynaklık ~%1,5)

            await oturum.Emirler.EmirVerAsync(new PiyasaEmri(hesap, thyao, EmirYonu.Al, adet: 50));
            await oturum.Emirler.EmirVerAsync(new LimitEmri(hesap, aapl, EmirYonu.Al, adet: 5, limitFiyati: limit));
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
                    ? $"{islem.Adet:0.####} adet @ {islem.Fiyat:N2} {islem.Varlik.ParaBirimi} = {islem.Tutar:N2} TRY (komisyon {islem.Komisyon:N2})"
                    : sonuc.HataMesaji ?? "";
                Console.WriteLine($"  Adım {adim,3}: {sonuc.Emir.Varlik.Sembol} {sonuc.Emir.Yon} → {sonuc.Durum}. {ayrinti}");
            }
        }

        Console.WriteLine($"\nUSDTRY: başlangıç {usdTryBaslangic:N4}, şimdi {await fiyatlar.GuncelFiyatAlAsync(usdTry):N4} TRY " +
            $"(kaynak: {fiyatlar.KullanilanKaynaklar["USDTRY"]})");

        await PortfoyuYazdir(oturum, "1. açılış sonunda");
    }   // oturum kapandı: bağlantı serbest, bellekteki her şey gitti

    // ---- 2. açılış: "uygulamayı kapatıp tekrar açtık" — her şey veritabanından okunur ----
    Console.WriteLine("\n... uygulama kapatıldı ve yeniden açıldı ...");
    using (var oturum = LidyaOturumu.DosyaIleAc(motor))
    {
        await PortfoyuYazdir(oturum, "2. açılış, veritabanından okundu");

        Console.WriteLine("\nSon işlemler (yerel saat):");
        foreach (var islem in oturum.Islemler.HesabinIslemleri(hesapId).Take(5))
            Console.WriteLine($"  {islem.Zaman.ToLocalTime():dd.MM.yyyy HH:mm:ss}  {islem.Varlik.Sembol,-6} {islem.Yon} {islem.Adet:0.####} adet, {islem.NetTutar:N2} TRY");
    }
}
catch (LidyaException ex)
{
    // Uygulamanın kendi hataları kullanıcıya anlamlı mesajla gösterilir.
    Console.WriteLine($"Hata: {ex.Message}");
}

// Hangi verinin nereden geldiği (günlük).
Console.WriteLine("\nVeri kaynakları:");
foreach (var satir in fiyatlar.Gunluk.Concat(kurServisi.Gunluk))
    Console.WriteLine($"  {satir}");

// Portföy özetini hesap para biriminde yazdırır.
async Task PortfoyuYazdir(LidyaOturumu oturum, string baslik)
{
    var hesap = oturum.Hesaplar.Getir(hesapId);
    var ozet = await hesaplayici.HesaplaAsync(hesap);

    Console.WriteLine($"\n--- Portföy: {hesap.Ad} ({ozet.ParaBirimi}) — {baslik} ---");
    foreach (var p in ozet.Pozisyonlar)
        Console.WriteLine(
            $"{p.Sembol,-6} {p.Adet.ToString("0.####"),6} adet | fiyat {p.GuncelFiyat,9:N2} {p.FiyatParaBirimi} | " +
            $"değer {p.GuncelDeger,12:N2} | K/Z {p.KarZarar,10:N2} (%{p.KarZararYuzdesi:N2})");
    Console.WriteLine($"Nakit           : {ozet.Nakit,12:N2}");
    Console.WriteLine($"Pozisyon değeri : {ozet.ToplamPozisyonDegeri,12:N2}");
    Console.WriteLine($"Toplam değer    : {ozet.ToplamDeger,12:N2}");
    Console.WriteLine($"Toplam K/Z      : {ozet.ToplamKarZarar,12:N2}");
}
