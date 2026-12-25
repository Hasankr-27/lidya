using System.Globalization;
using Lidya.Business.Motor;
using Lidya.Business.Servisler;
using Lidya.Domain.Emirler;
using Lidya.Domain.Enums;
using Lidya.Domain.Exceptions;
using Lidya.Domain.Modeller;

namespace Lidya.Business.YapayZeka;

/// <summary>
/// Emir taslağı hazırlanırken gereken veriler: aktif simülasyon, varlık listesi ve tahmin fonksiyonu.
/// BİLEREK yalnızca tahmin verir; emir kaydetme yolu (EmirServisi.EmirVer) buradan erişilebilir değildir.
/// </summary>
/// <param name="TahminEt">Emri kaydetmeden tahmini tutarı hesaplar (EmirServisi.TahminEtAsync).</param>
public sealed record EmirOrtami(Hesap Hesap, IReadOnlyList<Varlik> Varliklar, Func<Emir, Task<EmirTahmini>> TahminEt)
{
    /// <summary>Servislerden ortamı kurar: hesap ve varlıklar okunur, tahmin EmirServisi'ne yaptırılır.</summary>
    public static EmirOrtami Olustur(HesapServisi hesaplar, VarlikServisi varliklar, EmirServisi emirler, int hesapId) =>
        new(hesaplar.Getir(hesapId), varliklar.Listele(), emirler.TahminEtAsync);
}

/// <summary>
/// Asistana doğal dille verilen emir: cümle → yapılandırılmış JSON (model) → C# doğrulaması → onaylanacak taslak.
/// Emir hiçbir zaman burada kaydedilmez. Sonuç ya kullanıcıya gösterilecek bir taslak + özet ("Onaylıyor musun?")
/// ya da neyin anlaşılmadığını soran bir metindir. Kullanıcı onaylarsa arayüz yalnızca emir formunu doldurur;
/// emri kullanıcı "Emir ver" düğmesiyle kendisi verir.
/// </summary>
public sealed class DogalDilEmirServisi
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private readonly IYapilandirilmisYanitServisi _model;
    private readonly Func<CancellationToken, Task<EmirOrtami?>> _ortamKaynagi;

    /// <param name="model">JSON üreten servis: Gemini ya da çevrimdışı yedek.</param>
    /// <param name="ortamKaynagi">Aktif simülasyonun ortamı; simülasyon açık değilse null.</param>
    public DogalDilEmirServisi(IYapilandirilmisYanitServisi model, Func<CancellationToken, Task<EmirOrtami?>> ortamKaynagi)
    {
        _model = model;
        _ortamKaynagi = ortamKaynagi;
    }

    /// <summary>Son yanıtı veren servis ("Gemini" veya "Çevrimdışı yedek").</summary>
    public string AktifKaynak => _model.AktifKaynak;

    /// <summary>
    /// Cümleden emir taslağı hazırlar. İstisna fırlatmaz (iptal hariç): her sorun kullanıcıya soru/açıklama olarak döner.
    /// </summary>
    public async Task<EmirTaslagiSonucu> TaslakOlusturAsync(string mesaj, CancellationToken iptal = default)
    {
        try
        {
            var ortam = await _ortamKaynagi(iptal);
            if (ortam is null)
                return EmirTaslagiSonucu.Sor("Emir taslağı hazırlamak için önce bir simülasyon açık olmalı.");

            // 1) Model yalnızca alanları çıkarır (JSON). 2) Her şey C# ile doğrulanır.
            string json = await _model.JsonUretAsync(EmirTaslagiAyiklayici.Talimat(ortam.Varliklar), mesaj,
                EmirTaslagiAyiklayici.Sema, iptal);
            var karar = EmirTaslagiAyiklayici.Dogrula(EmirTaslagiAyiklayici.JsonuCoz(json), ortam.Varliklar, ortam.Hesap);
            if (!karar.Gecerli)
                return EmirTaslagiSonucu.Sor(karar.Soru!);

            // 3) Tahmini tutar: emir motorunun kurallarıyla (tutar çok küçükse reddedilir). Emir kaydedilmez.
            var emir = karar.Emir!;
            EmirTahmini? tahmin;
            try
            {
                tahmin = await ortam.TahminEt(emir);
            }
            catch (GecersizEmirException ex)
            {
                return EmirTaslagiSonucu.Sor($"Emri oluşturmadım: {ex.Message} Düzeltip yeniden yazar mısın?");
            }
            catch (LidyaException)
            {
                tahmin = null;   // fiyat/kur sorunu: taslak yine gösterilir, tutar "hesaplanamadı" yazılır
            }

            return new EmirTaslagiSonucu(karar.Taslak, emir.GetType().Name, tahmin, OzetMetni(karar.Taslak!, emir, tahmin),
                ortam.Hesap.Id);   // hangi simülasyonda hazırlandı: başka simülasyonda forma aktarılamaz
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return EmirTaslagiSonucu.Sor($"Emir taslağı şu an hazırlanamadı ({ex.Message}). Emri sağdaki formdan verebilirsin.");
        }
    }

    /// <summary>
    /// Kullanıcıya gösterilen özet, ör.: "AAPL için limit alış emri: 5 adet, 340,00 USD. Tahmini maliyet 68.068,00 TRY
    /// (komisyon dahil). Onaylıyor musun?" Sayılar C#'ta hesaplanır; modelin yazdığı metin kullanılmaz.
    /// </summary>
    public static string OzetMetni(EmirTaslagi taslak, Emir emir, EmirTahmini? tahmin)
    {
        string pb = emir.Varlik.ParaBirimi.ToString();
        string yon = taslak.Yon == EmirYonu.Al ? "alış" : "satış";
        string adet = taslak.Adet.ToString("#,0.##", Tr);

        string fiyatKismi = taslak.Tur switch
        {
            EmirTuru.Piyasa => tahmin?.GuncelFiyat is { } g ? $"güncel fiyattan (şu an {Para(g)} {pb})" : "güncel fiyattan",
            EmirTuru.Stop => $"stop fiyatı {Para(taslak.Fiyat!.Value)} {pb}",
            _ => $"{Para(taslak.Fiyat!.Value)} {pb}",
        };
        var parcalar = new List<string> { $"{taslak.Sembol} için {taslak.Tur.ToString().ToLower(Tr)} {yon} emri: {adet} adet, {fiyatKismi}." };

        if (tahmin?.NetTutar is { } net)
            parcalar.Add(taslak.Yon == EmirYonu.Al
                ? $"Tahmini maliyet {Para(net)} {tahmin.HesapParaBirimi} (komisyon dahil)."
                : $"Tahmini gelir {Para(net)} {tahmin.HesapParaBirimi} (komisyon düşülmüş).");
        else
            parcalar.Add("Tahmini tutar şu an hesaplanamadı (fiyat ya da kur alınamadı).");

        // Alışta nakit yetmiyorsa önceden söylenir: emir verilse bile gerçekleşirken "yetersiz bakiye" ile iptal edilir.
        if (taslak.Yon == EmirYonu.Al && tahmin?.NetTutar is { } gereken && gereken > emir.Hesap.Bakiye)
            parcalar.Add($"Uyarı: nakit bakiyen ({Para(emir.Hesap.Bakiye)} {tahmin.HesapParaBirimi}) bu tutara yetmiyor; " +
                         "emir verilirse gerçekleşirken iptal edilir.");

        // Limit/stop koşulu şimdiden sağlanıyorsa söylenir (çok biçimlilik: her emir kendi koşulunu bilir).
        if (taslak.Tur != EmirTuru.Piyasa && tahmin?.GuncelFiyat is { } guncel && emir.KosulSaglandiMi(guncel))
            parcalar.Add($"Not: güncel fiyat ({Para(guncel)} {pb}) bu koşulu zaten sağlıyor; emri verirsen hemen gerçekleşebilir.");

        parcalar.Add("Onaylıyor musun? Onaylarsan emir formu doldurulur; emri \"Emir ver\" düğmesiyle sen verirsin.");
        return string.Join(" ", parcalar);
    }

    private static string Para(decimal tutar) => tutar.ToString("N2", Tr);
}

/// <summary>
/// Doğal dille emrin sonucu. <see cref="Taslak"/> doluysa kullanıcı onayı beklenir (arayüz onay kartı gösterir);
/// boşsa <see cref="Metin"/> kullanıcıya sorulan sorudur. Hiçbir durumda emir kaydedilmiş değildir.
/// </summary>
/// <param name="EmirSinifi">Taslaktan üretilen Emir alt sınıfının adı: "PiyasaEmri", "LimitEmri" veya "StopEmri".</param>
/// <param name="HesapId">Taslağın hazırlandığı simülasyonun (hesabın) Id'si; taslak yoksa null.</param>
public sealed record EmirTaslagiSonucu(EmirTaslagi? Taslak, string? EmirSinifi, EmirTahmini? Tahmin, string Metin, int? HesapId = null)
{
    public const string BaskaSimulasyonMesaji =
        "Bu emir taslağı başka bir simülasyonda hazırlandı; bu simülasyonda forma aktarılamaz. Emri yeniden yazın.";

    public bool OnayBekliyor => Taslak is not null;

    /// <summary>
    /// Taslak forma aktarılmadan önce çağrılır: taslak, şu an açık olan simülasyonda hazırlanmış olmalı. Başka bir
    /// simülasyonun taslağı (tahmini tutar, bakiye ve pozisyon o hesaba göre hesaplandı) forma aktarılamaz.
    /// </summary>
    /// <exception cref="GecersizEmirException">Onay bekleyen taslak yok ya da taslak başka bir simülasyona ait.</exception>
    public void FormaAktarimiDogrula(int aktifHesapId)
    {
        if (Taslak is null)
            throw new GecersizEmirException("Forma aktarılacak bir emir taslağı yok.");
        if (HesapId != aktifHesapId)
            throw new GecersizEmirException(BaskaSimulasyonMesaji);
    }

    public static EmirTaslagiSonucu Sor(string soru) => new(null, null, null, soru);
}
