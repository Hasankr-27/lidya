using System.Globalization;
using System.Net;
using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Kur;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Exceptions;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Business.Gecmis;

/// <summary>
/// Döviz çiftlerinin (USDTRY...) geçmişi: TCMB günlük kur arşivi.
/// Adres: https://www.tcmb.gov.tr/kurlar/YYYYMM/DDMMYYYY.xml (today.xml ile aynı biçim, ücretsiz, anahtar gerekmez).
/// Bir günün dosyası o günün TÜM kurlarını içerdiği için gün başına tek istek atılır (5 döviz çifti birden dolar).
/// Hafta sonu ve resmi tatillerde dosya yoktur (HTTP 404): o gün atlanır. Değer olarak canlı fiyatla aynı
/// referans kullanılır: Döviz Satış (ForexSelling), Unit'e bölünmüş (bkz. TcmbKurServisi).
/// </summary>
public class TcmbGecmisKaynagi : AralikliGecmisKaynagi
{
    public static readonly Uri VarsayilanTemelAdres = new("https://www.tcmb.gov.tr/kurlar/");

    private readonly Uri _temelAdres;

    public override string Ad => FiyatKaynaklari.Tcmb;

    /// <param name="istekAraligi">İki istek arası bekleme (varsayılan 1 sn; TCMB'yi yormamak için).</param>
    public TcmbGecmisKaynagi(HttpClient http, TimeSpan? istekAraligi = null, Uri? temelAdres = null)
        : base(http, istekAraligi ?? TimeSpan.FromSeconds(1))
    {
        _temelAdres = temelAdres ?? VarsayilanTemelAdres;
    }

    public override bool Destekler(Varlik varlik) =>
        varlik.Piyasa == Piyasa.Doviz && DovizFiyatSaglayici.DovizCiftiCoz(varlik.Sembol, out _);

    /// <summary>Bir günün arşiv dosyasının adresi: .../kurlar/202611/27112026.xml</summary>
    public Uri GunAdresi(DateOnly gun) =>
        new(_temelAdres, $"{gun.ToString("yyyyMM", CultureInfo.InvariantCulture)}/{gun.ToString("ddMMyyyy", CultureInfo.InvariantCulture)}.xml");

    public override async Task<IReadOnlyList<FiyatKaydi>> GetirAsync(IReadOnlyList<EksikGunler> istekler,
        ICollection<string> gunluk, CancellationToken iptal = default)
    {
        var kayitlar = new List<FiyatKaydi>();

        // Hangi gün hangi varlıklar için gerekli? Her gün için tek istek.
        var gunlereGore = istekler
            .SelectMany(i => i.Gunler.Select(g => (Gun: g, i.Varlik)))
            .GroupBy(x => x.Gun)
            .OrderBy(g => g.Key);

        int yokSayisi = 0;
        foreach (var grup in gunlereGore)
        {
            var gun = grup.Key;
            using var istek = new HttpRequestMessage(HttpMethod.Get, GunAdresi(gun));
            var sonuc = await SiraylaGetirAsync(istek, iptal);

            if (sonuc.Kod == HttpStatusCode.NotFound)
            {
                yokSayisi++;   // tatil: o gün kur yayımlanmamış
                continue;
            }
            if (!sonuc.Basarili)
            {
                gunluk.Add($"TCMB {gun:dd.MM.yyyy}: alınamadı ({sonuc.Hata ?? $"HTTP {(int)sonuc.Kod!}"}), atlandı.");
                continue;
            }

            GunlukKurlar kurlar;
            try
            {
                kurlar = TcmbKurServisi.XmlCozumle(sonuc.Govde!, DateTime.UtcNow);
            }
            catch (KurBulunamadiException ex)
            {
                gunluk.Add($"TCMB {gun:dd.MM.yyyy}: dosya okunamadı ({ex.Message}), atlandı.");
                continue;
            }

            // Dosya başka bir günün kurunu veriyorsa (tatilde önceki iş günü gibi) o günü kaydetme: aynı kur iki kez yazılmasın.
            if (kurlar.KurTarihi != gun)
            {
                yokSayisi++;
                continue;
            }

            foreach (var (_, varlik) in grup)
            {
                if (DovizFiyatSaglayici.DovizCiftiCoz(varlik.Sembol, out var birim)
                    && kurlar.TlKarsiliklari.TryGetValue(birim, out var kur))
                {
                    kayitlar.Add(new FiyatKaydi(varlik, kur, FiyatKaynaklari.GunlukZaman(gun), FiyatKaydiTuru.Gunluk, Ad));
                }
            }
        }

        if (yokSayisi > 0)
            gunluk.Add($"TCMB: {yokSayisi} gün için kur dosyası yok (resmi tatil), atlandı.");
        return kayitlar;
    }
}
