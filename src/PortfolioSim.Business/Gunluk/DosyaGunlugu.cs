using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace PortfolioSim.Business.Gunluk;

/// <summary>
/// Günlüğü bir metin dosyasının sonuna ekler; her satır:  2026-12-07 14:05:31 [Asistan] mesaj
/// Aynı satır Visual Studio'nun Output penceresine de (Trace) yazılır.
/// Dosyaya yazılamazsa (izin, disk dolu) uygulama çökmez; günlük yalnızca yardımcıdır.
/// </summary>
public sealed class DosyaGunlugu : IUygulamaGunlugu
{
    public const string VarsayilanDosyaAdi = "portfoysim.log";

    /// <summary>Dosya bu boyutu (1 MB) geçince "portfoysim.log.1" adıyla yedeklenir ve yeni dosya başlar.</summary>
    public const long VarsayilanEnBuyukBoyut = 1024 * 1024;

    private readonly string _yol;
    private readonly TimeProvider _zaman;
    private readonly long _enBuyukBoyut;
    private readonly object _kilit = new();   // iki iş parçacığı aynı anda yazarsa satırlar karışmasın

    /// <param name="yol">Günlük dosyası; verilmezse exe'nin yanındaki portfoysim.log.</param>
    /// <param name="enBuyukBoyut">Döndürme sınırı (bayt); testler küçük değer verir.</param>
    public DosyaGunlugu(string? yol = null, TimeProvider? zaman = null, long enBuyukBoyut = VarsayilanEnBuyukBoyut)
    {
        _yol = yol ?? Path.Combine(AppContext.BaseDirectory, VarsayilanDosyaAdi);
        _zaman = zaman ?? TimeProvider.System;
        _enBuyukBoyut = enBuyukBoyut;
    }

    /// <summary>Döndürülen eski günlüğün yolu (portfoysim.log.1). En fazla bir eski dosya tutulur.</summary>
    public string EskiYol => _yol + ".1";

    /// <summary>Günlük dosyasının tam yolu (arayüz ipucunda gösterir).</summary>
    public string Yol => _yol;

    public void Yaz(string kaynak, string mesaj)
    {
        string satir = SatirOlustur(_zaman.GetLocalNow(), kaynak, mesaj);
        Trace.WriteLine(satir);
        try
        {
            lock (_kilit)
            {
                GerekirseDondur();
                File.AppendAllText(_yol, satir + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"Günlük dosyasına yazılamadı: {ex.Message}");
        }
    }

    /// <summary>
    /// Dosya sınırı geçtiyse eskisini ".1" adına taşır (varsa önceki ".1" silinir). Böylece günlük diskte en fazla
    /// yaklaşık iki katı yer kaplar ve sınırsız büyümez.
    /// </summary>
    private void GerekirseDondur()
    {
        var bilgi = new FileInfo(_yol);
        if (!bilgi.Exists || bilgi.Length < _enBuyukBoyut)
            return;
        File.Move(_yol, EskiYol, overwrite: true);
    }

    /// <summary>Satır biçimi; mesajdaki satır sonları boşluğa çevrilir (her olay tek satır).</summary>
    public static string SatirOlustur(DateTimeOffset zaman, string kaynak, string mesaj) =>
        $"{zaman.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} [{kaynak}] {mesaj.ReplaceLineEndings(" ")}";
}
