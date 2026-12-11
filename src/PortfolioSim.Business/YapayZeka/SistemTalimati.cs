using System.Globalization;
using System.Reflection;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Asistanın sistem talimatı. Metinler kodda değil, ayrı dosyalardadır (YapayZeka/Talimatlar/):
///   SistemTalimati.txt    → asistanın kuralları (tavsiye vermez, fiyat tahmini yapmaz, kısa ve Türkçe cevap verir)
///   UygulamaBilgileri.txt → emir türleri, komisyon gibi uygulamanın sabit kuralları; model bunlara dayanarak açıklar
/// Dosyalar derlemeye gömülü kaynak (EmbeddedResource) olarak eklenir; exe nereden çalışırsa çalışsın bulunur ve
/// talimatı değiştirmek için C# koduna dokunmak gerekmez.
/// </summary>
public static class SistemTalimati
{
    private const string KaynakOneki = "PortfolioSim.Business.YapayZeka.Talimatlar.";
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Asistanın kuralları (SistemTalimati.txt).</summary>
    public static string Kurallar { get; } = KaynakOku("SistemTalimati.txt");

    /// <summary>
    /// Modele gönderilecek tam talimat: kurallar + uygulama bilgileri.
    /// Komisyon oranı parametre olarak gelir; böylece emir motorunun kullandığı oranla her zaman aynıdır.
    /// </summary>
    /// <param name="komisyonOrani">0.001 = binde 1.</param>
    public static string Olustur(decimal komisyonOrani)
    {
        string bilgiler = KaynakOku("UygulamaBilgileri.txt").Replace("{KOMISYON}", KomisyonMetni(komisyonOrani));
        return Kurallar + Environment.NewLine + Environment.NewLine + bilgiler;
    }

    /// <summary>Örn. 0.001 → "gerçekleşen işlem tutarının %0,1'i (binde 1) ..."</summary>
    public static string KomisyonMetni(decimal komisyonOrani)
    {
        if (komisyonOrani <= 0)
            return "Bu simülasyonda komisyon alınmaz.";

        string yuzde = (komisyonOrani * 100).ToString("0.####", Tr);
        string binde = (komisyonOrani * 1000).ToString("0.##", Tr);
        return $"gerçekleşen işlem tutarının %{yuzde}'i (binde {binde}), hesap para biriminde. " +
               "Alışta tutara eklenir, satışta tutardan düşülür.";
    }

    internal static string KaynakOku(string dosya)
    {
        using var akis = Assembly.GetExecutingAssembly().GetManifestResourceStream(KaynakOneki + dosya)
            ?? throw new InvalidOperationException($"Talimat dosyası bulunamadı: {dosya}");
        using var okuyucu = new StreamReader(akis);
        return okuyucu.ReadToEnd().Trim();
    }
}
