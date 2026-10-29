using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Domain.Modeller;

/// <summary>
/// Uygulamanın desteklediği varlık listesi (kripto yok). Veritabanı başlangıç verisi ve demo bu listeyi kullanır.
/// Her çağrıda yeni nesneler üretir; böylece farklı DbContext'ler aynı nesneyi paylaşmaz.
/// </summary>
public static class VarlikKatalogu
{
    public static List<Varlik> Olustur() => new()
    {
        // ABD hisseleri — USD ile fiyatlanır
        new("AAPL", "Apple", VarlikTuru.Hisse, Piyasa.ABD, ParaBirimi.USD),
        new("MSFT", "Microsoft", VarlikTuru.Hisse, Piyasa.ABD, ParaBirimi.USD),
        new("NVDA", "NVIDIA", VarlikTuru.Hisse, Piyasa.ABD, ParaBirimi.USD),
        new("TSLA", "Tesla", VarlikTuru.Hisse, Piyasa.ABD, ParaBirimi.USD),
        new("AMZN", "Amazon", VarlikTuru.Hisse, Piyasa.ABD, ParaBirimi.USD),

        // BIST hisseleri — TRY ile fiyatlanır
        new("THYAO", "Türk Hava Yolları", VarlikTuru.Hisse, Piyasa.BIST, ParaBirimi.TRY),
        new("GARAN", "Garanti BBVA", VarlikTuru.Hisse, Piyasa.BIST, ParaBirimi.TRY),
        new("ASELS", "Aselsan", VarlikTuru.Hisse, Piyasa.BIST, ParaBirimi.TRY),
        new("EREGL", "Ereğli Demir Çelik", VarlikTuru.Hisse, Piyasa.BIST, ParaBirimi.TRY),
        new("BIMAS", "BİM Mağazalar", VarlikTuru.Hisse, Piyasa.BIST, ParaBirimi.TRY),

        // Döviz çiftleri — 1 birim yabancı paranın TL karşılığı, TRY ile fiyatlanır
        new("USDTRY", "ABD Doları / Türk Lirası", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY),
        new("EURTRY", "Euro / Türk Lirası", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY),
        new("GBPTRY", "İngiliz Sterlini / Türk Lirası", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY),
        new("CHFTRY", "İsviçre Frangı / Türk Lirası", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY),
        new("JPYTRY", "Japon Yeni / Türk Lirası", VarlikTuru.Doviz, Piyasa.Doviz, ParaBirimi.TRY),
    };
}
