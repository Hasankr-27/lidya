using System.Globalization;
using PortfolioSim.Business.Portfoy;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.UI.Sunum;

/// <summary>
/// Domain ve Business nesnelerini grid satırlarına çevirir. Hesap yapmaz, sadece biçimlendirir:
/// tüm tutarlar Business katmanından hazır gelir (PortfoyHesaplayici, IslemServisi...).
/// Sayılar Türkçe biçimde yazılır: 1.234.567,89
/// </summary>
public static class SatirDonusturucu
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    // ---- Biçimlendirme yardımcıları (özet etiketleri de kullanır) ----

    /// <summary>12345.6 → "12.345,60" (para birimi olmadan, giriş kutularına hazır değer yazmak için).</summary>
    public static string Sayi(decimal tutar) => tutar.ToString("N2", Tr);

    /// <summary>12345.6 → "12.345,60 TRY"</summary>
    public static string Para(decimal tutar, ParaBirimi birim) => $"{tutar.ToString("N2", Tr)} {birim}";

    /// <summary>Kâr/zarar için işaretli tutar: 150 → "+150,00 TRY", -20 → "-20,00 TRY"</summary>
    public static string IsaretliPara(decimal tutar, ParaBirimi birim) =>
        (tutar > 0 ? "+" : "") + Para(tutar, birim);

    /// <summary>3.456 → "%+3,46" (Türkçede yüzde işareti başta yazılır).</summary>
    public static string Yuzde(decimal yuzde) =>
        "%" + (yuzde > 0 ? "+" : "") + yuzde.ToString("N2", Tr);

    /// <summary>Yön oklu yüzde: artışta "▲ %+0,36", düşüşte "▼ %-0,12", değişmediyse "• %0,00".</summary>
    public static string YonluYuzde(decimal yuzde) =>
        (yuzde > 0 ? "▲ " : yuzde < 0 ? "▼ " : "• ") + Yuzde(yuzde);

    /// <summary>Tutarın önüne değişim yönüne göre ok koyar (üst paneldeki portföy değeri için).</summary>
    public static string YonOku(decimal degisim) => degisim > 0 ? "▲ " : degisim < 0 ? "▼ " : "";

    /// <summary>
    /// Fiyat, varlığın kendi para biriminde. Döviz çiftlerinde 4 ondalık gösterilir,
    /// çünkü kurlar küçük adımlarla değişir (JPYTRY ≈ 0,28 gibi).
    /// </summary>
    public static string Fiyat(decimal fiyat, Varlik varlik) => Fiyat(fiyat, varlik.Tur, varlik.ParaBirimi);

    private static string Fiyat(decimal fiyat, VarlikTuru tur, ParaBirimi birim) =>
        $"{fiyat.ToString(tur == VarlikTuru.Doviz ? "N4" : "N2", Tr)} {birim}";

    /// <summary>Hisseler tam adet ("50"), döviz kesirli olabilir ("150,50").</summary>
    public static string Adet(decimal adet, VarlikTuru tur) =>
        adet.ToString(tur == VarlikTuru.Hisse ? "N0" : "N2", Tr);

    // ---- Dönüşümler ----

    /// <param name="deger">PortfoyHesaplayici'nın hesapladığı pozisyon değeri.</param>
    /// <param name="varlik">Pozisyonun varlığı (adet ve fiyat biçimi için tür bilgisi).</param>
    /// <param name="hesapParaBirimi">Maliyet, değer ve kâr/zarar bu para birimindedir.</param>
    public static PozisyonSatiri PozisyonaCevir(PozisyonDegeri deger, Varlik varlik, ParaBirimi hesapParaBirimi) => new()
    {
        Sembol = deger.Sembol,
        PiyasaDeger = varlik.Piyasa,
        Adet = Adet(deger.Adet, varlik.Tur),
        GuncelFiyat = Fiyat(deger.GuncelFiyat, varlik.Tur, deger.FiyatParaBirimi),
        OrtalamaMaliyet = Para(deger.OrtalamaMaliyet, hesapParaBirimi),
        Maliyet = Para(deger.Maliyet, hesapParaBirimi),
        GuncelDeger = Para(deger.GuncelDeger, hesapParaBirimi),
        KarZarar = IsaretliPara(deger.KarZarar, hesapParaBirimi),
        KarZararYuzdesi = Yuzde(deger.KarZararYuzdesi),

        AdetSayi = deger.Adet,
        GuncelFiyatSayi = deger.GuncelFiyat,
        OrtalamaMaliyetSayi = deger.OrtalamaMaliyet,
        MaliyetSayi = deger.Maliyet,
        GuncelDegerSayi = deger.GuncelDeger,
        KarZararSayi = deger.KarZarar,
        KarZararYuzdesiSayi = deger.KarZararYuzdesi,
    };

    /// <param name="islem">Emir gerçekleştiyse ona ait işlem kaydı; yoksa null.</param>
    /// <param name="hesapParaBirimi">İşlemin net tutarı bu para birimindedir.</param>
    public static EmirSatiri EmreCevir(Emir emir, Islem? islem, ParaBirimi hesapParaBirimi)
    {
        // Limit ve stop emirlerinin fiyatı alt sınıfta durur; piyasa emrinin fiyatı yoktur.
        decimal? emirFiyati = emir switch
        {
            LimitEmri limit => limit.LimitFiyati,
            StopEmri stop => stop.StopFiyati,
            _ => null,
        };

        return new EmirSatiri
        {
            No = emir.Id,
            Tarih = emir.OlusturmaZamani.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", Tr),
            Sembol = emir.Varlik.Sembol,
            PiyasaDeger = emir.Varlik.Piyasa,
            Yon = emir.Yon == EmirYonu.Al ? "Al" : "Sat",
            Tur = TurAdi(emir),
            Adet = Adet(emir.Adet, emir.Varlik.Tur),
            EmirFiyati = emirFiyati is { } f ? Fiyat(f, emir.Varlik) : "—",
            Durum = DurumAdi(emir.Durum),
            GerceklesenFiyat = islem is null ? "" : Fiyat(islem.Fiyat, emir.Varlik),
            NetTutar = islem is null ? "" : Para(islem.NetTutar, hesapParaBirimi),

            Zaman = emir.OlusturmaZamani,
            AdetSayi = emir.Adet,
            EmirFiyatiSayi = emirFiyati ?? 0,
            GerceklesenFiyatSayi = islem?.Fiyat ?? 0,
            NetTutarSayi = islem?.NetTutar ?? 0,
        };
    }

    /// <param name="islem">Gerçekleşmiş işlem kaydı (IslemServisi'nden).</param>
    /// <param name="hesapParaBirimi">İşlemin tutarı ve komisyonu bu para birimindedir.</param>
    public static IslemSatiri IslemeCevir(Islem islem, ParaBirimi hesapParaBirimi) => new()
    {
        Tarih = islem.Zaman.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", Tr),   // veritabanında UTC
        Sembol = islem.Varlik.Sembol,
        PiyasaDeger = islem.Varlik.Piyasa,
        Yon = islem.Yon == EmirYonu.Al ? "Alış" : "Satış",
        Adet = Adet(islem.Adet, islem.Varlik.Tur),
        Fiyat = Fiyat(islem.Fiyat, islem.Varlik),
        Tutar = Para(islem.Tutar, hesapParaBirimi),
        Komisyon = Para(islem.Komisyon, hesapParaBirimi),

        Zaman = islem.Zaman,
        YonDeger = islem.Yon,
        AdetSayi = islem.Adet,
        FiyatSayi = islem.Fiyat,
        TutarSayi = islem.Tutar,
        KomisyonSayi = islem.Komisyon,
    };

    /// <param name="fiyat">Güncel fiyat; alınamadıysa null.</param>
    /// <param name="oncekiFiyat">Bir önceki güncellemedeki fiyat; ilk güncellemede null.</param>
    /// <param name="kaynak">Fiyatın geldiği kaynak adı (BilesikFiyatSaglayici.KullanilanKaynaklar).</param>
    public static VarlikSatiri VarligaCevir(Varlik varlik, decimal? fiyat, decimal? oncekiFiyat, string? kaynak)
    {
        decimal degisim = fiyat is { } yeni && oncekiFiyat is { } eski && eski != 0
            ? Math.Round((yeni - eski) / eski * 100m, 2)
            : 0m;

        return new VarlikSatiri
        {
            Sembol = varlik.Sembol,
            Ad = varlik.Ad,
            Piyasa = PiyasaAdi(varlik.Piyasa),
            Tur = varlik.Tur == VarlikTuru.Hisse ? "Hisse" : "Döviz",
            ParaBirimi = varlik.ParaBirimi.ToString(),
            GuncelFiyat = fiyat is { } f ? Fiyat(f, varlik) : "alınamadı",
            Degisim = oncekiFiyat is null ? "" : YonluYuzde(degisim),
            Kaynak = kaynak ?? "",
            GuncelFiyatSayi = fiyat ?? 0,
            DegisimSayi = degisim,
            PiyasaDeger = varlik.Piyasa,
            TurDeger = varlik.Tur,
            ParaBirimiDeger = varlik.ParaBirimi,
        };
    }

    // ---- Grafik seviyeleri ----

    /// <summary>Ortalama maliyet çizgisi. <paramref name="maliyet"/> varlığın para biriminde olmalı.</summary>
    public static GrafikSeviyesi MaliyetSeviyesi(Varlik varlik, decimal maliyet) =>
        new(varlik.Sembol, SeviyeTuru.Maliyet, maliyet, $"Ort. maliyet: {Fiyat(maliyet, varlik)}");

    /// <summary>
    /// Bekleyen limit/stop emrinin seviyesi ("Limit alış 48,50"). Piyasa emrinin fiyatı olmadığından null döner.
    /// </summary>
    public static GrafikSeviyesi? EmirSeviyesi(Emir emir)
    {
        decimal? fiyat = emir switch
        {
            LimitEmri limit => limit.LimitFiyati,
            StopEmri stop => stop.StopFiyati,
            _ => null,
        };
        if (fiyat is not { } f)
            return null;

        string yon = emir.Yon == EmirYonu.Al ? "alış" : "satış";
        string sayi = f.ToString(emir.Varlik.Tur == VarlikTuru.Doviz ? "N4" : "N2", Tr);
        return new GrafikSeviyesi(emir.Varlik.Sembol, SeviyeTuru.BekleyenEmir, f, $"{TurAdi(emir)} {yon} {sayi}");
    }

    // ---- Enum'ların Türkçe karşılıkları ----

    public static string TurAdi(Emir emir) => emir switch
    {
        LimitEmri => "Limit",
        StopEmri => "Stop",
        PiyasaEmri => "Piyasa",
        _ => emir.GetType().Name,
    };

    public static string DurumAdi(EmirDurumu durum) => durum switch
    {
        EmirDurumu.Bekliyor => "Bekliyor",
        EmirDurumu.Gerceklesti => "Gerçekleşti",
        EmirDurumu.IptalEdildi => "İptal edildi",
        _ => durum.ToString(),
    };

    public static string PiyasaAdi(Piyasa piyasa) => piyasa switch
    {
        Piyasa.ABD => "ABD",
        Piyasa.BIST => "BIST",
        Piyasa.Doviz => "Döviz",
        _ => piyasa.ToString(),
    };
}
