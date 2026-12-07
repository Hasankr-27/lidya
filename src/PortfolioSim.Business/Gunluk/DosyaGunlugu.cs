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

    private readonly string _yol;
    private readonly TimeProvider _zaman;
    private readonly object _kilit = new();   // iki iş parçacığı aynı anda yazarsa satırlar karışmasın

    /// <param name="yol">Günlük dosyası; verilmezse exe'nin yanındaki portfoysim.log.</param>
    public DosyaGunlugu(string? yol = null, TimeProvider? zaman = null)
    {
        _yol = yol ?? Path.Combine(AppContext.BaseDirectory, VarsayilanDosyaAdi);
        _zaman = zaman ?? TimeProvider.System;
    }

    /// <summary>Günlük dosyasının tam yolu (arayüz ipucunda gösterir).</summary>
    public string Yol => _yol;

    public void Yaz(string kaynak, string mesaj)
    {
        string satir = SatirOlustur(_zaman.GetLocalNow(), kaynak, mesaj);
        Trace.WriteLine(satir);
        try
        {
            lock (_kilit)
                File.AppendAllText(_yol, satir + Environment.NewLine, Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"Günlük dosyasına yazılamadı: {ex.Message}");
        }
    }

    /// <summary>Satır biçimi; mesajdaki satır sonları boşluğa çevrilir (her olay tek satır).</summary>
    public static string SatirOlustur(DateTimeOffset zaman, string kaynak, string mesaj) =>
        $"{zaman.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} [{kaynak}] {mesaj.ReplaceLineEndings(" ")}";
}
