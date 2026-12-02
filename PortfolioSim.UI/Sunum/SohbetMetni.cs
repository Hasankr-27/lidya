using System.Text.RegularExpressions;

namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Modelin cevabı bazen Markdown işaretleri içerir (**kalın**, "* madde", "# başlık"). Sohbet balonu düz metin
/// gösterdiği için bu işaretler okunur hale getirilir: yıldızlar atılır, madde işaretleri "•" olur.
/// Yalnızca görünümü değiştirir; anlamı değiştirmez.
/// </summary>
public static partial class SohbetMetni
{
    public static string Temizle(string metin)
    {
        string s = metin.Replace("\r\n", "\n");
        s = MaddeIsareti().Replace(s, "${bosluk}• ");   // "* madde" / "- madde" → "• madde"
        s = Baslik().Replace(s, "");                    // "## Başlık" → "Başlık"
        s = s.Replace("**", "").Replace("__", "");
        return s.Trim();
    }

    [GeneratedRegex(@"^(?<bosluk>[ \t]*)[\*\-][ \t]+", RegexOptions.Multiline)]
    private static partial Regex MaddeIsareti();

    [GeneratedRegex(@"^[ \t]*#{1,6}[ \t]+", RegexOptions.Multiline)]
    private static partial Regex Baslik();
}
