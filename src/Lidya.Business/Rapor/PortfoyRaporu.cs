namespace Lidya.Business.Rapor;

/// <summary>
/// PDF raporundaki pozisyon tablosunun bir satırı. Metinler biçimlendirilmiş hâldedir (Türkçe sayı biçimi);
/// arayüz yalnızca çizer. KarZarar ham değeri, satırı yeşil/kırmızı boyamak için ayrıca tutulur.
/// </summary>
public record RaporSatiri(
    string Sembol,
    string Adet,
    string OrtalamaMaliyet,
    string GuncelFiyat,
    string GuncelDeger,
    string KarZarar,
    string KarZararYuzdesi,
    decimal KarZararDegeri);

/// <summary>Portföy raporunun tüm içeriği. PortfoyRaporuHazirlayici üretir, arayüz PDF'e çizer.</summary>
public record PortfoyRaporu(
    string Baslik,
    string SimulasyonAdi,
    string OlusturmaZamani,
    string NakitBakiye,
    IReadOnlyList<string> KolonBasliklari,
    IReadOnlyList<RaporSatiri> Satirlar,
    string ToplamPortfoyDegeri,
    string ToplamKarZarar,
    decimal ToplamKarZararDegeri,
    string VeriKaynagi,
    string Uyari)
{
    /// <summary>Pozisyon yoksa tablo yerine yazılacak not.</summary>
    public const string BosPortfoyNotu = "Bu simülasyonda açık pozisyon yok.";
}
