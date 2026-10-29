using System.Text;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Motor;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

Console.OutputEncoding = Encoding.UTF8;

Console.WriteLine("=== PortfolioSim demo ===");
Console.WriteLine("Bu bir simülasyondur, gerçek alım-satım yapılmaz. Yatırım tavsiyesi değildir.\n");

// 1) Hesap, varlık ve simüle fiyat kaynağı (seed sabit: her çalıştırmada aynı sonuç).
var hesap = new Hesap("Demo Kullanıcı", 10_000m);
var varlik = new Varlik("THYAO", "Türk Hava Yolları", VarlikTuru.Hisse, 200m);
var fiyatlar = new SimuleFiyatSaglayici(new Dictionary<string, decimal> { ["THYAO"] = 200m }, seed: 42, oynaklik: 0.03m);

// 2) 185 TL'ye 10 adet limit alış emri ver.
var emir = new LimitEmri(hesap, varlik, EmirYonu.Alis, adet: 10, limitFiyati: 185m);
var motor = new EmirMotoru();
motor.EmirEkle(emir);

Console.WriteLine($"Başlangıç bakiyesi : {hesap.Bakiye:N2} TL");
Console.WriteLine($"Emir               : THYAO 10 adet limit ALIŞ @ {emir.LimitFiyati:N2} TL (fiyat bu seviyeye inince alınır)\n");

// 3) Emir gerçekleşene kadar piyasayı adım adım ilerlet (en fazla 1000 adım).
const int enFazlaAdim = 1000;
for (int adim = 1; adim <= enFazlaAdim && emir.Durum == EmirDurumu.Bekliyor; adim++)
{
    var islemler = motor.Isle(fiyatlar);
    Console.WriteLine($"Adım {adim,3}: THYAO = {varlik.GuncelFiyat,7:N2} TL  | emir durumu: {emir.Durum}");

    foreach (var islem in islemler)
        Console.WriteLine($"  >> GERÇEKLEŞTİ: {islem.Adet} adet @ {islem.Fiyat:N2} TL = {islem.Tutar:N2} TL");
}

// 4) Sonuç özeti.
Console.WriteLine();
if (emir.Durum == EmirDurumu.Gerceklesti)
{
    var pozisyon = hesap.PozisyonBul(varlik)!;
    Console.WriteLine($"Kalan bakiye       : {hesap.Bakiye:N2} TL");
    Console.WriteLine($"Pozisyon           : {pozisyon.Adet} adet THYAO, ortalama maliyet {pozisyon.OrtalamaMaliyet:N2} TL");
}
else
{
    Console.WriteLine($"{enFazlaAdim} adımda fiyat limite inmedi, emir hâlâ bekliyor.");
}

foreach (var uyari in motor.Uyarilar)
    Console.WriteLine($"Uyarı: {uyari}");
