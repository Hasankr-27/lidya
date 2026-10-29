using System.Text;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Business.Motor;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

Console.OutputEncoding = Encoding.UTF8;

Console.WriteLine("=== PortfolioSim demo ===");
Console.WriteLine("Bu bir simülasyondur, gerçek alım-satım yapılmaz. Yatırım tavsiyesi değildir.\n");

// 1) Simüle piyasa (seed sabit: her çalıştırmada aynı sonuç), kurlar aynı piyasadan okunur.
var piyasa = new SimuleFiyatSaglayici(seed: 7, oynaklik: 0.02m);
var kurServisi = new SimuleKurServisi(piyasa);

// Bileşik sağlayıcı: gerçek API'ler (Finnhub, Frankfurter) ileride SaglayiciKaydet ile bağlanacak.
// Şimdilik kayıtlı sağlayıcı yok, her şey simülasyondan gelir.
var fiyatlar = new BilesikFiyatSaglayici(piyasa);
var motor = new EmirMotoru(fiyatlar, kurServisi, komisyonOrani: 0.001m);
var hesaplayici = new PortfoyHesaplayici(fiyatlar, kurServisi);

// 2) Hesap aç ve 100.000 TRY yatır.
var varliklar = VarlikKatalogu.Olustur();
Varlik Bul(string sembol) => varliklar.First(v => v.Sembol == sembol);
var aapl = Bul("AAPL");
var thyao = Bul("THYAO");

var hesap = new Hesap("Demo Hesap");   // varsayılan para birimi TRY
hesap.ParaYatir(100_000m);
Console.WriteLine($"Hesap: {hesap.Ad}, bakiye {hesap.Bakiye:N2} {hesap.ParaBirimi}");

// 3) Emirler: THYAO piyasa alışı (hemen) ve AAPL için mevcut fiyatın %3 altına limit alış.
decimal aaplFiyat = await fiyatlar.GuncelFiyatAlAsync(aapl);
decimal limit = Math.Round(aaplFiyat * 0.97m, 2);
var aaplEmri = new LimitEmri(hesap, aapl, EmirYonu.Al, adet: 5, limitFiyati: limit);

motor.EmirEkle(new PiyasaEmri(hesap, thyao, EmirYonu.Al, adet: 50));
motor.EmirEkle(aaplEmri);

Console.WriteLine($"AAPL şu an {aaplFiyat:N2} USD (USDTRY {piyasa.MevcutFiyat("USDTRY"):N4})");
Console.WriteLine($"Emir: 5 adet AAPL limit ALIŞ @ {limit:N2} USD (fiyat bu seviyeye inince alınır)\n");

// 4) Piyasayı adım adım ilerlet, AAPL emri gerçekleşene kadar (en fazla 500 adım).
const int enFazlaAdim = 500;
for (int adim = 1; adim <= enFazlaAdim && aaplEmri.Durum == EmirDurumu.Bekliyor; adim++)
{
    piyasa.AdimIlerle();
    var sonuclar = await motor.BekleyenleriIsleAsync();
    var islemler = sonuclar.Where(s => s.Islem is not null).Select(s => s.Islem!);

    if (adim % 10 == 0)   // ekranı doldurmamak için her 10 adımda bir yaz
        Console.WriteLine($"Adım {adim,3}: AAPL = {piyasa.MevcutFiyat("AAPL"),8:N2} USD");

    foreach (var islem in islemler)
        Console.WriteLine(
            $"  >> Adım {adim}: {islem.Varlik.Sembol} {islem.Adet} adet @ {islem.Fiyat:N2} {islem.Varlik.ParaBirimi} " +
            $"= {islem.Tutar:N2} {hesap.ParaBirimi} (komisyon {islem.Komisyon:N2})");
}

if (aaplEmri.Durum == EmirDurumu.Bekliyor)
    Console.WriteLine($"\n{enFazlaAdim} adımda AAPL limite inmedi, emir hâlâ bekliyor.");

// 5) Portföy özeti, hepsi hesap para biriminde.
var ozet = await hesaplayici.HesaplaAsync(hesap);
Console.WriteLine($"\n--- Portföy ({ozet.ParaBirimi}) ---");
foreach (var p in ozet.Pozisyonlar)
    Console.WriteLine(
        $"{p.Sembol,-6} {p.Adet,6} adet | fiyat {p.GuncelFiyat,9:N2} {p.FiyatParaBirimi} | " +
        $"değer {p.GuncelDeger,12:N2} | K/Z {p.KarZarar,10:N2} (%{p.KarZararYuzdesi:N2})");
Console.WriteLine($"Nakit           : {ozet.Nakit,12:N2}");
Console.WriteLine($"Pozisyon değeri : {ozet.ToplamPozisyonDegeri,12:N2}");
Console.WriteLine($"Toplam değer    : {ozet.ToplamDeger,12:N2}");
Console.WriteLine($"Toplam K/Z      : {ozet.ToplamKarZarar,12:N2}");

foreach (var uyari in fiyatlar.Uyarilar)
    Console.WriteLine($"Uyarı: {uyari}");
