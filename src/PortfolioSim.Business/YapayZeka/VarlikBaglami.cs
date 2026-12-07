using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Business.YapayZeka;

/// <summary>
/// Asistana gönderilecek TEK BİR varlığın bilgisinin sayı hâli (bkz. VarlikOzetiUreticisi).
/// Bütün hesaplar C# tarafında yapılır; model yalnızca hazır sayıları okur.
/// Birim fiyatlar varlığın kendi para biriminde (<see cref="FiyatParaBirimi"/>), tutarlar hesap para birimindedir.
/// </summary>
/// <param name="GunlukDegisimYuzdesi">Önceki günün son kaydına göre değişim (%); geçmiş yoksa null.</param>
/// <param name="Donem">Son 30 günün değişimi ve aralığı; fiyat geçmişi yoksa null.</param>
/// <param name="Pozisyon">Kullanıcının bu varlıktaki pozisyonu; yoksa null.</param>
public sealed record VarlikBaglami(
    string Sembol,
    string Ad,
    Piyasa Piyasa,
    ParaBirimi FiyatParaBirimi,
    ParaBirimi HesapParaBirimi,
    decimal GuncelFiyat,
    decimal? OncekiKapanis,
    decimal? GunlukDegisimYuzdesi,
    DonemOzeti? Donem,
    VarlikPozisyonu? Pozisyon,
    IReadOnlyList<BekleyenEmirOzeti> BekleyenEmirler,
    AlimEtkisi Alim);

/// <summary>Fiyat geçmişinden bir dönemin özeti. Fiyatlar varlığın para birimindedir.</summary>
/// <param name="GunSayisi">İstenen dönem (takvim günü).</param>
/// <param name="IlkKayitZamani">Dönemdeki ilk kaydın zamanı (UTC); geçmiş daha kısaysa dönem buradan başlar.</param>
/// <param name="DegisimYuzdesi">İlk kayıttan güncel fiyata değişim (%).</param>
/// <param name="EnDusuk">Dönemin en düşük değeri (kayıtlar + güncel fiyat).</param>
/// <param name="EnYuksek">Dönemin en yüksek değeri (kayıtlar + güncel fiyat).</param>
public sealed record DonemOzeti(
    int GunSayisi,
    DateTime IlkKayitZamani,
    decimal IlkFiyat,
    decimal DegisimYuzdesi,
    decimal EnDusuk,
    decimal EnYuksek,
    int KayitSayisi);

/// <summary>Kullanıcının o varlıktaki pozisyonu; tutarlar hesap para biriminde.</summary>
/// <param name="Agirlik">Pozisyonun toplam portföy değerindeki payı (%).</param>
public sealed record VarlikPozisyonu(
    decimal Adet,
    decimal OrtalamaMaliyet,
    decimal GuncelDeger,
    decimal KarZarar,
    decimal KarZararYuzdesi,
    decimal Agirlik);

/// <summary>
/// "Bu kadar adet alınırsa ne olur?" hesabı (piyasa emri, güncel fiyattan, komisyon dahil). Tutarlar hesap para biriminde.
/// </summary>
/// <param name="AdetBelirtildi">Kullanıcı adet yazdı mı? Yazmadıysa 1 adet için hesaplanır.</param>
/// <param name="Kur">Varlık para birimi hesap para biriminden farklıysa 1 birimin karşılığı; aynıysa null.</param>
/// <param name="AlimSonrasiAgirlik">Alım sonrası pozisyonun portföydeki payı (%); nakit yetmiyorsa null.</param>
/// <param name="AlinabilecekEnFazlaAdet">Mevcut nakitle (komisyon dahil) alınabilecek en fazla tam adet.</param>
public sealed record AlimEtkisi(
    decimal Adet,
    bool AdetBelirtildi,
    decimal? Kur,
    decimal Tutar,
    decimal Komisyon,
    decimal ToplamMaliyet,
    decimal Nakit,
    bool NakitYeterli,
    decimal? AlimSonrasiAgirlik,
    decimal AlinabilecekEnFazlaAdet);
