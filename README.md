# Lidya — Portföy ve Emir Simülatörü

**Lidya, sanal bir hesapla hisse ve döviz emirleri vermeyi deneyen bir masaüstü portföy simülatörüdür; gerçek alım-satım yapmaz ve gerçek para kullanmaz.**

- **Emir türleri:** piyasa, limit ve stop emirleri; koşul sağlanınca emir otomatik gerçekleşir.
- **Çoklu simülasyon:** birden fazla sanal hesap açılır, aralarında geçilir, yeniden adlandırılır ve silinir.
- **Gerçek referans verisi:** döviz kurları TCMB'den, ABD hisseleri Finnhub'dan gelir; gün içi hareket simüledir.
- **Yapay zeka asistanı:** kavramları açıklar, aktif simülasyonu özetler, doğal dille yazılan emri onaya sunar; tavsiye vermez.
- **Kalıcı fiyat geçmişi:** fiyatlar SQLite'taki `FiyatGecmisi` tablosunda saklanır, grafikler buradan çizilir.

**Teknolojiler:** C# / .NET 10 · DevExpress WinForms · EF Core + SQLite · TCMB · Finnhub · Google Gemini · xUnit

Nesne Tabanlı Programlama dersi dönem projesi (bireysel).

> ⚠️ Bu uygulama bir **simülasyondur**. Gerçek alım-satım yapmaz ve **yatırım tavsiyesi değildir**.

![Lidya ana ekranı: portföy, özet kartları ve emir formu](docs/portföy.png)

## İçindekiler

1. [Tanım ve özellikler](#tanım-ve-özellikler)
2. [Ekran görüntüleri](#ekran-görüntüleri)
3. [Mimari](#mimari)
4. [Veritabanı](#veritabanı)
5. [Veri kaynakları](#veri-kaynakları)
6. [Yapay zeka](#yapay-zeka)
7. [Kurulum ve çalıştırma](#kurulum-ve-çalıştırma)
8. [Test](#test)
9. [Proje yapısı](#proje-yapısı)
10. [Yapay zeka kullanım beyanı](#yapay-zeka-kullanım-beyanı)
11. [Lisans ve akademik not](#lisans-ve-akademik-not)

## Tanım ve özellikler

Lidya, **gerçek para kullanmayan** bir borsa simülatörüdür. Kullanıcı sanal bir hesapla
piyasa, limit ve stop emirleri verir; fiyat emrin koşuluna ulaşınca emir otomatik gerçekleşir,
bakiye ve portföy güncellenir.

### Ayrıntılı özellikler

- **DevExpress WinForms arayüzü** (koyu tema): Portföy, Emirler, Yatırımlarım, Varlıklar, Grafik ve Asistan sekmeleri;
  `GridControl` tabloları, `ChartControl` fiyat/portföy grafikleri, sağda canlı önizlemeli emir formu.
- Bekleyen emir **Emirler** sekmesinde sağ tık → **"Emri iptal et"** (veya `Delete`) ile onaylanarak iptal edilir;
  iptal nedeni ("Kullanıcı iptali") "Açıklama" kolonunda görünür. Kayıt silinmez, durumu "İptal edildi" olur.
- **Asistandan emir iptali**: "THYAO emrimi iptal et" ya da "bekleyen emirlerimi iptal et" yazılınca asistan emri
  kendisi iptal etmez; eşleşen bekleyen emirleri bir **iptal kartında** listeler, kullanıcı **"İptal et"**e basınca
  iptal edilir. Yalnızca "Bekliyor" durumundaki emir iptal edilir; gerçekleşmiş emir için "gerçekleşmiş emir iptal
  edilemez" denir. Kart hazırlandığı simülasyona bağlıdır, başka simülasyonda çalışmaz (`EmirIptalTaslagi.Uygula`,
  `EmirServisi.KullaniciIptaliYap`).
- **Asistana doğal dille emir**: "AAPL'yi 340 dolardan 5 adet al" yazılınca asistan onay bekleyen bir **emir taslağı
  kartı** gösterir; onaylanırsa yalnızca emir formu doldurulur, emri kullanıcı "Emir ver" ile kendisi verir
  (bkz. [Doğal dille emir](#doğal-dille-emir)).

- Üç emir türü: **piyasa** (hemen), **limit** (alışta fiyat limite inince, satışta limite çıkınca), **stop** (satışta fiyat stopun altına düşünce, alışta stopun üstüne çıkınca).
- Varlıklar (kripto yok): **ABD hisseleri** (AAPL, MSFT, NVDA, TSLA, AMZN — USD), **BIST hisseleri** (THYAO, GARAN, ASELS, EREGL, BIMAS — TRY) ve **döviz çiftleri** (USDTRY, EURTRY, GBPTRY, CHFTRY, JPYTRY).
- Her hesabın tek para birimi var (varsayılan TRY); emir maliyeti ve portföy değeri kur servisiyle hesap para birimine çevrilir.
- Hesap bakiyesi ve pozisyon (adet, ortalama maliyet) takibi, isteğe bağlı komisyon. Satış emri (piyasa, limit, stop) kaydedilmeden önce kontrol edilir: satılabilir adet = pozisyon − aynı varlıktaki bekleyen satışlar; fazlası reddedilir ("THYAO pozisyonunuz yok, satış emri verilemez." / "En fazla X adet satabilirsiniz (Y adet bekleyen satış emrinde)."). Emir formu satış seçiliyken satılabilir adedi gösterir. İşlem anında yetersiz bakiye veya pozisyon olursa emir iptal edilir.
- Portföy özeti: pozisyonların güncel değeri ve kâr/zararı.
- **PDF portföy raporu**: üst şeritteki "PDF raporu al" düğmesi; simülasyon adı, tarih, nakit, pozisyon tablosu
  (sembol, adet, ortalama maliyet, güncel fiyat, değer, K/Z, K/Z %), toplamlar, veri kaynağı ve "yatırım tavsiyesi
  değildir" notu. Veri Business katmanında hazırlanır (`PortfoyRaporuHazirlayici`, testli), arayüz DevExpress
  XtraPrinting ile yalnızca çizer.
- Birden fazla **simülasyon** (hesap): üstteki seçiciden aralarında geçiş, "Simülasyonlar" penceresinde liste
  (ad, oluşturma tarihi, para birimi, nakit, toplam portföy değeri, işlem sayısı), yeniden adlandırma ve silme.
  Uygulama açılınca en son kullanılan simülasyon açılır.
- Döviz kurları doğrudan **TCMB**'nin resmi günlük kurlarından, ABD hisseleri **Finnhub**'dan (anahtar tanımlıysa) gelir; BIST hisseleri simülasyondur. Gün içi hareket her durumda simüledir (bkz. [Veri kaynakları](#veri-kaynakları)). Gerçek kaynak hata verirse uygulama simülasyona düşer.
- SQLite veritabanında hesap, varlık, pozisyon, emir ve işlem kayıtları.
- xUnit ile otomatik testler ve konsol demosu.

### Yol haritası
- [x] Gerçek döviz kurları (TCMB günlük resmi kuru; Frankfurter alternatif)
- [x] Gerçek ABD hisse fiyatları (Finnhub)
- [x] DevExpress Windows Forms arayüzü
- [x] Yapay zeka asistanı, 1. aşama: finans kavramlarını açıklar (Gemini, çevrimdışı yedek; alım-satım tavsiyesi vermez)
- [x] Yapay zeka asistanı, 2. aşama: aktif simülasyonun portföy özeti (dağılım, yoğunlaşma, kâr/zarar)
- [x] Yapay zeka asistanı, 3. aşama: Finnhub şirket bilgisi (haber, analist görünümü) ve görünüm kartı
- [x] Yapay zeka asistanı, görsel risk cevabı: pozisyon ağırlığı ve para birimi grafikleri, Gemini yalnızca yorumlar
- [ ] Gerçek BIST fiyatları (kapsam dışı; simülasyon olarak kalıyor)

### Teknolojiler

| Alan | Kullanılan |
|---|---|
| Dil / platform | C#, .NET 10 |
| Veritabanı | SQLite + Entity Framework Core 10 |
| Test | xUnit |
| Arayüz | DevExpress WinForms 26.1 (`XtraForm`, `GridControl`, `ChartControl`, `XtraTabControl`, `LookUpEdit`) |
| Yapay zeka | Google Gemini API (anahtar yoksa çevrimdışı yedek) |
| Sürüm kontrolü | Git, GitHub |

## Ekran görüntüleri

Görseller `docs/` klasöründedir.

### Portföy

![Portföy sekmesi](docs/portföy.png)

Açık pozisyonların adedi, ortalama maliyeti, güncel değeri ve kâr/zararı; özet kartları ve sağda emir formu.

### Emirler

![Emirler sekmesi](docs/emirler.png)

Verilen emirlerin türü, durumu ve seviyesi; bekleyen emir sağ tıkla iptal edilir, iptal nedeni "Açıklama" kolonunda görünür.

### Yatırımlarım

![Yatırımlarım sekmesi](docs/yatırımlar.png)

Gerçekleşmiş tüm alış ve satışlar; alttaki şeritte toplam alış, toplam satış, ödenen komisyon ve işlem sayısı.

### Varlıklar

![Varlıklar sekmesi](docs/varlıklar.png)

On beş varlığın anlık (simüle) fiyatı ve o an kullanılan fiyat kaynağı (TCMB, Finnhub veya Simülasyon).

### Grafik

![Grafik sekmesi](docs/grafik.png)

`FiyatGecmisi` tablosundan çizilen iki grafik: seçili varlığın fiyatı ve portföyün toplam değeri.

### Asistan

![Asistan sekmesi](docs/asistan.png)

Yapay zeka asistanı: kavram açıklama, portföy özeti, görünüm kartı ve doğal dille emir için onay kartı.

![Asistan sekmesi: portföy riski ve piyasa özeti](docs/asistan2.png)

Hazır sorular: portföyün risk dağılımı, günün öne çıkanları ve son 30 günde en çok hareket eden varlıklar.

### PDF portföy raporu

![PDF portföy raporu](docs/pdf_olusturma.png)

"PDF raporu al" düğmesiyle oluşturulan rapor: simülasyon adı, tarih, nakit, pozisyon tablosu, toplamlar, veri kaynağı ve "yatırım tavsiyesi değildir" notu.

## Mimari

Beş katman (UI, ConsoleDemo, Business, Data, Domain) ve ayrı bir test projesi vardır. Bağımlılık tek yönlüdür: arayüz
ve konsol demosu yalnızca Business'ı, Business Data'yı,
Data Domain'i görür. Domain hiçbir katmana bağlı değildir; arayüzde iş mantığı yoktur.

```
Lidya.UI ──────────┐
Lidya.ConsoleDemo ─┴─▶ Lidya.Business ──▶ Lidya.Data ──▶ Lidya.Domain
Lidya.Tests ────────▶ Business, Data, Domain
```

| Katman | Görevi |
|---|---|
| `Lidya.UI` | DevExpress WinForms arayüzü. İş mantığı içermez: veriyi Business'tan alır, `Sunum/` altındaki dönüştürücülerle satırlara çevirip grid'lere bağlar; uzun işler `Task.Run` ile arka planda, kontroller yalnızca UI thread'inde güncellenir. |
| `Lidya.Domain` | Sınıflar, enum'lar, özel exception'lar. Başka katmana bağımlı değil. |
| `Lidya.Data` | EF Core `LidyaContext`, migration'lar, generic depo (repository) sınıfları. |
| `Lidya.Business` | İş mantığı: fiyat sağlayıcılar (simüle, döviz, Finnhub, bileşik), kur servisleri (TCMB, Frankfurter, yedekli, simüle), kaynak kurulumu (`VeriKaynaklari`), `EmirMotoru`, `PortfoyHesaplayici`, CRUD servisleri. |
| `Lidya.Tests` | xUnit testleri (emir koşulları, bakiye, veritabanı eşlemesi). |
| `Lidya.ConsoleDemo` | Konsolda kısa demo akışı. |

### Kullanılan OOP kavramları


| Kavram | Nerede |
|---|---|
| Soyut sınıf | `Emir`, `SohbetOgesi` (mesaj balonu ve görünüm kartı), `KapaliUcKaydi` (bellek / veritabanı), `KurServisiTemel` (şablon metod), `GunlukKurServisiTemel` (önbellek + son başarılı kur), `ReferansliFiyatSaglayiciTemel` (gerçek referans + simüle hareket), `LidyaException` |
| Kalıtım ve çok biçimlilik | `PiyasaEmri`, `LimitEmri`, `StopEmri`; her biri `KosulSaglandiMi` metodunu kendi kuralıyla yazar. `TcmbKurServisi` (XML) ve `FrankfurterKurServisi` (JSON) aynı soyut atadan türer, birbirinin yerine takılabilir. `DovizFiyatSaglayici` ve `FinnhubFiyatSaglayici` referans fiyatı farklı yerden alır |
| Arayüz (interface) | `IYapayZekaServisi` (`GeminiServisi`, `SahteYapayZekaServisi`), `ISirketVerisiKaynagi` (`FinnhubSirketVerisiKaynagi`), `IFiyatSaglayici` (`SimuleFiyatSaglayici`, `DovizFiyatSaglayici`, `FinnhubFiyatSaglayici`, `BilesikFiyatSaglayici`), `IKurServisi`, `IKurOnbellegi`, `IVeriDeposu<T>` |
| Generic yapılar | `IVeriDeposu<T>`, `VeriDeposu<T>`, `UcSonucu<T>` (Finnhub uç sonucu: veri ya da neden; görünüm kartında da kullanılır), generic `UcGetirAsync<T>`, `List<T>`, `Dictionary<K,V>`, `Task<T>` |
| Kapsülleme | `private set` property'ler; `Hesap.Bakiye` yalnızca `ParaYatir`/`ParaCek` ile değişir; pozisyon listesi `IReadOnlyList` olarak açılır |
| Özel exception | Ortak atası `LidyaException` olan `YetersizBakiyeException`, `YetersizPozisyonException`, `GecersizEmirException`, `KurBulunamadiException`, `FiyatAlinamadiException` ve ondan türeyen `HizSiniriAsildiException`, `YapayZekaYanitiAlinamadiException`, `GecersizSoruException` |
| İstisna yönetimi | `EmirMotoru` her emri kendi `try/catch`'inde işler: beklenmeyen hata dahil hiçbir hata dışarı taşmaz, hatalı emir nedeniyle birlikte iptal edilir, diğer emirler (başka simülasyonlardakiler dahil) işlenmeye devam eder. Açılışta eski bozuk bekleyen emirler onarılır (`BozukEmirleriOnarAsync`). Bozuk veritabanında `VeritabaniKurtarici` Türkçe, yol gösteren mesaj verir |
| Katmanlı mimari | Domain / Data / Business ayrımı |

## Veritabanı

SQLite + Entity Framework Core. Uygulama açılışında (`LidyaOturumu`) `VeriTabaniBaslatici`
çalışır: bekleyen migration'ları uygular ve `VarlikKatalogu`'ndaki 15 varlıktan eksik olanları ekler
(tekrar çalıştırınca çoğaltmaz). Veritabanı dosyası `portfoysim.db`'dir ve repoya girmez.

### Tablolar

| Tablo | Önemli sütunlar | Not |
|---|---|---|
| **Hesaplar** | `Ad`, `ParaBirimi` (varsayılan TRY), `Bakiye`, `OlusturmaZamani`, `SonKullanimZamani` | Arayüzde "simülasyon"; bakiye hesap para birimindedir, açılışta en son kullanılan açılır |
| **Varliklar** | `Sembol` (benzersiz), `Ad`, `Tur`, `Piyasa`, `ParaBirimi` | Fiyat saklanmaz, sağlayıcıdan gelir |
| **Pozisyonlar** | `HesapId`, `VarlikId`, `Adet`, `OrtalamaMaliyet` | Maliyet hesap para biriminde; (HesapId, VarlikId) benzersiz |
| **Emirler** | `HesapId`, `VarlikId`, `Yon`, `Adet`, `Durum`, `OlusturmaZamani`, `EmirTuru`, `LimitFiyati`, `StopFiyati`, `IptalNedeni` | Üç emir türü tek tabloda (TPH), `EmirTuru`: Piyasa / Limit / Stop. İptal edilen emrin nedeni saklanır |
| **Kurlar** | `ParaBirimi` (benzersiz), `TlKarsiligi`, `KurTarihi`, `CekilmeZamani`, `Kaynak` | Günlük kur önbelleği; her para birimi için tek kayıt, her gün güncellenir |
| **Islemler** | `EmirId`, `HesapId`, `VarlikId`, `Yon`, `Adet`, `Fiyat`, `Tutar`, `Komisyon`, `Zaman` | `Fiyat` varlığın, `Tutar` ve `Komisyon` hesabın para biriminde |
| **FiyatGecmisi** | `VarlikId`, `Fiyat`, `Zaman`, `Tur` (dakikalık / günlük), `Kaynak` | Grafikler için; varlığa aittir, hesaba değil |
| **KapaliUclar** | `Saglayici` + `Uc` (birlikte benzersiz), `AnahtarIzi`, `HttpKodu`, `DogrulamaZamani` | Planda kapalı API uçları (HTTP 403); her açılışta yeniden denenmesin diye. Anahtar değil, yalnızca kısa SHA-256 izi saklanır |

### İlişkiler

```
Hesaplar 1───* Pozisyonlar *───1 Varliklar
Hesaplar 1───* Emirler     *───1 Varliklar
Hesaplar 1───* Islemler    *───1 Varliklar
Emirler  1───* Islemler
```

- Simülasyon (hesap) silinince emirleri, işlemleri ve pozisyonları da **tek transaction'da** silinir; yetim kayıt kalmaz.
  Fiyat geçmişi varlığa ait olduğu için silinmez. Son kalan simülasyon silinemez.
- Simülasyon adı boş olamaz ve başka bir simülasyonun adıyla aynı olamaz (Türkçe kurallarla, büyük/küçük harf fark etmez).
- Emir, işlem veya pozisyonda kullanılan varlık ve gerçekleşmiş emir silinemez (geçmiş korunur).
- Enum'lar okunabilir metin, para/fiyat alanları `decimal` (18,4), zamanlar UTC saklanır.
- Bir emrin gerçekleşmesi (emir durumu, bakiye, pozisyon, işlem kaydı) tek transaction'da yazılır.

### Migration'lar (8 adet)

| Migration | İçerik |
|---|---|
| `IlkMigration` | Beş tablonun ilk hâli |
| `ParaBirimiVePiyasa` | Hesap ve varlığa para birimi, varlığa piyasa, işleme tutar ve komisyon; varlıktan fiyat sütunu kaldırıldı |
| `KurOnbellegi` | Günlük kurlar için `Kurlar` tablosu |
| `FiyatGecmisi` | Grafikler için `FiyatGecmisi` tablosu |
| `FiyatKaynagiVeTuru` | Fiyat kaydına kaynak ve tür (dakikalık / günlük) |
| `HesapTarihleri` | Hesaba oluşturma ve son kullanım zamanı; eski hesaplara ilk emirlerinin zamanı yazılır |
| `KapaliUclar` | Planda kapalı API uçlarını hatırlayan `KapaliUclar` tablosu |
| `EmirIptalNedeni` | Emre iptal nedeni (`IptalNedeni`, en fazla 300 karakter) |

### CRUD işlemleri

Arayüz veritabanına doğrudan erişmez; Business katmanındaki servisler generic depolar (`IVeriDeposu<T>`) üzerinden çalışır.

| Tablo | Oluşturma | Okuma | Güncelleme | Silme | Servis |
|---|---|---|---|---|---|
| Hesaplar | Yeni simülasyon | Liste, son kullanılan | Ad değiştirme, para yatırma/çekme | Emir, işlem ve pozisyonlarıyla birlikte | `HesapServisi` |
| Emirler | Emir verme | Liste, tekil | İptal, gerçekleşme | Yalnızca gerçekleşmemiş emir | `EmirServisi` |
| Varliklar | Katalogdan ekleme | Sembolle | Ad değiştirme | Kullanılmayan varlık | `VarlikServisi` |
| Islemler | Emir gerçekleşince | Liste, tekil | — (geçmiş değişmez) | Tekil | `IslemServisi` |

Girdiler hem Domain constructor'larında hem servislerde doğrulanır (boş ad, negatif tutar, yetersiz bakiye vb.);
hata durumunda özel exception'lar Türkçe ve anlamlı bir mesajla arayüze iletilir.

## Veri kaynakları

> ⚠️ Uygulama **gerçek alım-satım yapmaz**; emirler, bakiye ve portföy tamamen sanaldır. Gösterilen fiyatlar
> yatırım kararı için kullanılmamalıdır ve **yatırım tavsiyesi değildir**.

| Varlık | Kaynak | Güncellenme |
|---|---|---|
| **Döviz** (USDTRY, EURTRY, GBPTRY, CHFTRY, JPYTRY) | **TCMB** resmi günlük kuru + **simüle gün içi hareket** | TCMB iş günlerinde günde bir kez, saat **15:30'dan sonra** yayınlar. Uygulama açılışta bir kez çeker, sonra saatte bir tazeler. |
| **ABD hisseleri** (AAPL, MSFT, NVDA, TSLA, AMZN) | **Finnhub** gerçek zamanlı fiyat + **simüle gün içi hareket** | Borsa saatlerinde gerçek zamanlı; sembol başına en fazla 30 saniyede bir istek. Anahtar yoksa simülasyon. |
| **BIST hisseleri** (THYAO, GARAN, ASELS, EREGL, BIMAS) | Tamamen **simülasyon** | Örnek başlangıç değerlerinden rastgele yürüyüş; gerçek fiyat değildir. |
| **Kur çevirisi** (örn. AAPL USD → TRY hesap) | Önce TCMB kuru, alınamazsa simülasyon | `YedekliKurServisi` |

**Gün içi hareket her üçünde de simüledir.** Gerçek kaynaktan gelen değer yalnızca **referans** (başlangıç noktası)
olarak kullanılır; ekranda gördüğünüz dalgalanma rastgele yürüyüşle bu değerin etrafında üretilir. Yeni bir gerçek değer
geldiğinde (TCMB'nin yeni günlük kuru, Finnhub'da yeni işlem) simülasyon o değere yeniden sabitlenir. ABD borsası
kapalıyken Finnhub hep aynı fiyatı verir; fiyat ekranda yine hareket eder ama bu **anlık piyasa fiyatı değildir**.
Bu kalıp `ReferansliFiyatSaglayiciTemel` soyut sınıfında bir kez yazılmıştır; `DovizFiyatSaglayici` ve
`FinnhubFiyatSaglayici` ondan türer.

Varlıklar sekmesindeki **Fiyat kaynağı** kolonu ve alt çubuk o an kullanılan kaynağı gösterir:
`TCMB + simüle gün içi hareket`, `Finnhub + simüle gün içi hareket` veya `Simülasyon`.

### TCMB (döviz)

- Uç: `https://www.tcmb.gov.tr/kurlar/today.xml` — ücretsiz, **API anahtarı gerekmez**. Tek istekte tüm kurlar gelir.
- **Referans fiyat olarak `ForexSelling` (Döviz Satış) kullanılır.** Döviz (Forex) kurları elektronik işlemler içindir;
  Efektif (Banknote) kurları nakit içindir ve makası daha geniştir. Satış kuru, bankaların ve resmi işlemlerin referans
  aldığı yaygın değerdir. Alış/satış ortalaması yerine tek ve resmi bir değer seçildi.
- **`Unit` alanına dikkat:** bazı para birimleri 100 birim üzerinden kote edilir (JPY genelde `Unit=100`).
  XML'deki değer "Unit birim kaç TL" demektir; 1 birimin TL karşılığı için **Unit'e bölünür**. Bölünmezse Japon Yeni 100 kat yanlış çıkar.
- TCMB kurları iş günlerinde 15:30'dan sonra güncellenir. Hafta sonu ve tatillerde `today.xml` son iş gününün kurunu verir
  ya da hiç gelmeyebilir; bu durumda **son başarılı kur** önbellekten (bellek ve veritabanındaki `Kurlar` tablosu) kullanılır.
- Önbellek: açılışta bir kez çekilir, sonra **saatte bir** tazelenir; fiyat akışının her adımında istek atılmaz.
  Başarısız bir denemeden sonra 5 dakika tekrar denenmez.
- Ağ hatası, zaman aşımı (10 sn), HTTP hatası veya bozuk XML olur **ve** önbellekte hiç kur yoksa `KurBulunamadiException`
  fırlar; döviz fiyatı ve kur çevirisi simülasyona düşer.

### Frankfurter (alternatif kur servisi)

`FrankfurterKurServisi` (`api.frankfurter.dev`, TCMB sağlayıcısı, anahtar gerekmez) silinmedi; varsayılan artık TCMB'dir.
İki servis de `GunlukKurServisiTemel` soyut sınıfından türer ve `IKurServisi`'ni uygular, bu yüzden biri diğerinin yerine
takılabilir (çok biçimlilik):

```csharp
var kaynaklar = VeriKaynaklari.Kur(http, piyasa, onbellek, finnhubAnahtari,
    gunlukKur: new FrankfurterKurServisi(http, onbellek));   // TCMB yerine Frankfurter
```

### Finnhub (ABD hisseleri)

- Uç: `GET https://finnhub.io/api/v1/quote?symbol=AAPL`. Yanıttaki `c` (son fiyat) referans olarak kullanılır.
- Anahtar URL'ye değil `X-Finnhub-Token` başlığına konur (Finnhub ikisini de kabul eder); böylece adres bir günlüğe düşse bile anahtar görünmez.
- Ücretsiz plan dakikada ~60 istek: sembol başına **30 saniyelik önbellek** ve dakikada en fazla 50 istek atan **hız sınırlayıcı** var.
  Sunucu `429` döndürürse 1 dakika hiç istek atılmaz.
- `429`, ağ hatası, zaman aşımı, geçersiz JSON veya bilinmeyen sembol: `FiyatAlinamadiException`
  (429 için ondan türeyen `HizSiniriAsildiException`); o hisse simülasyona düşer ve uyarı günlüğe yazılır.
- **Anahtar tanımlı değilse** uygulama çökmez: Finnhub hiç devreye girmez, ABD hisseleri sessizce simülasyondan gelir.

#### Finnhub anahtarını tanımlama

1. [finnhub.io](https://finnhub.io/register) üzerinden ücretsiz hesap açın ve panelden API anahtarınızı alın.
2. Anahtarı **`FINNHUB_API_KEY`** ortam değişkenine yazın. Anahtar koda, `appsettings` dosyasına veya repoya **yazılmaz**.

   Windows (kalıcı, kullanıcı düzeyinde — sonra Visual Studio'yu / terminali yeniden açın):

   ```powershell
   setx FINNHUB_API_KEY "<anahtarınız>"
   ```

   Sadece o terminal oturumu için:

   ```powershell
   $env:FINNHUB_API_KEY = "<anahtarınız>"
   dotnet run --project Lidya.UI
   ```

3. Uygulamayı açın; Varlıklar sekmesinde ABD hisselerinin kaynağı `Finnhub + simüle gün içi hareket` olmalıdır.

### Kaynakların kurulumu

Hangi piyasanın hangi kaynaktan geldiği tek yerde, Business katmanındaki `VeriKaynaklari` sınıfında kurulur;
arayüz ve konsol demosu bunu kullanır:

```
Piyasa.ABD   → FinnhubFiyatSaglayici (anahtar varsa)   ─┐
Piyasa.Doviz → DovizFiyatSaglayici (TcmbKurServisi)     ├─▶ BilesikFiyatSaglayici ──hata──▶ SimuleFiyatSaglayici
Piyasa.BIST  → (kayıtlı değil)                          ─┘
```

Hangi sembolün hangi kaynaktan geldiği `BilesikFiyatSaglayici.KullanilanKaynaklar`'da, kaynak değişiklikleri ve hatalar
`Gunluk` / `Uyarilar`'da tutulur (alt çubuğun ipucunda görünür). Testler gerçek API'lere istek atmaz; HTTP için
`SahteHttpIsleyici` kullanılır.

### Ücretsiz API sınırları

Proje Finnhub'ın **ücretsiz** anahtarıyla çalışır. Uçlar 02.12.2026'da bu anahtarla gerçek istekle denendi:

| Uç | Ücretsiz planda | Ne için | Karta / uygulamaya etkisi |
|---|---|---|---|
| `quote` | ✅ açık (200) | ABD hisselerinin anlık fiyatı | Güncel fiyat gerçek |
| `company-news` | ✅ açık (200) | Son 7 günün haber başlıkları | Haber listesi gösterilir |
| `stock/recommendation` | ✅ açık (200) | Analist al/tut/sat sayıları | Kartın **Analist görünümü** bölümü dolu (Olumlu ▲ / Olumsuz ▼ / Karışık) |
| `stock/metric` | ✅ açık (200) | F/K, 52 hafta en yüksek/en düşük | Varlık özetinde temel veriler |
| `stock/price-target` | ❌ kapalı (403) | Konsensüs fiyat hedefi | Kartın **Fiyat hedefi** bölümü: *"Fiyat hedefi: Finnhub ücretsiz planında kapalı."* |
| `stock/candle` | ❌ kapalı (403) | Geçmiş günlük kapanışlar | ABD geçmişi yalnızca uygulama açıkken birikir; **20/50 günlük ortalamalar** ABD'de ilk günlerde "yetersiz veri" der. BIST (simüle) ve döviz (TCMB arşivi) etkilenmez |

Kapalı uçlar nasıl ele alınır:

- **403 bir arıza değil, plan sınırıdır.** Uç `UcSonucu.PlandaKapali` olarak işaretlenir; arayüz hata mesajı yerine
  soluk bir not gösterir, asistan da "bu veriye ulaşamadım" yerine "ücretsiz planda kapalı" der.
- **Her açılışta yeniden denenmez.** 403 alınan uç veritabanındaki `KapaliUclar` tablosuna yazılır (`VeritabaniKapaliUcKaydi`);
  **7 gün** boyunca, uygulama kapanıp açılsa bile o uca hiç istek atılmaz. Süre dolunca bir kez denenir; açılmışsa kayıt
  silinir. Böylece ücretsiz planın dakikada ~60 isteklik sınırı boşuna harcanmaz.
- **Anahtar değişirse hemen denenir.** Kayıtta anahtarın kendisi değil, SHA-256 özetinin ilk 12 karakteri (iz)
  tutulur; ücretli bir anahtara geçildiğinde iz tutmaz ve uç beklemeden yeniden denenir.
- **401 (anahtar geçersiz) kalıcı yazılmaz**; yalnızca 30 dakika beklenir, çünkü anahtar düzeltilebilir.

## Yapay zeka

Uygulamadaki **Asistan** sekmesi, finans kavramlarını (emir türleri, komisyon, temel kavramlar) açıklayan ve
**aktif simülasyonun** durumunu (dağılım, yoğunlaşma, kâr/zarar, nakit, bekleyen emirler) özetleyen bir sohbet
asistanıdır. Bir varlık sorulduğunda ("AAPL almamı önerir misin?") tavsiye vermez ama o varlığın verilerini
(fiyat, 30 günlük değişim, pozisyon, tahmini maliyet; ABD hisselerinde Finnhub'dan haber ve analist görünümü)
düzenli biçimde aktarır.

> ⚠️ Yapay zeka **yatırım tavsiyesi vermez**. Eğitim amaçlıdır.

**Kısaca:**

- **Ne yapar:** finans kavramlarını açıklar; aktif simülasyonun portföyünü özetler; sorulan varlığın verilerini
  (fiyat, 30 günlük değişim, pozisyon, tahmini maliyet, kaynaklı analist görünümü) aktarır; doğal dille yazılan emri
  ayıklayıp onay kartı olarak gösterir.
- **Ne yapmaz:** alım-satım tavsiyesi vermez, fiyat tahmini yapmaz, emri kendisi kaydetmez, sayı uydurmaz.
- **Neden:** uygulama bir eğitim simülatörüdür ve dil modelleri piyasayı bilemez (ayrıntı:
  [Neden tavsiye vermiyor?](#neden-tavsiye-vermiyor)).

### Hangi servis?

| Servis | Ne zaman | Gösterge |
|---|---|---|
| **Google Gemini** (`GeminiServisi`) | `GEMINI_API_KEY` tanımlı ve Gemini yanıt veriyorsa | `● Gemini` |
| **Çevrimdışı yedek** (`SahteYapayZekaServisi`) | Anahtar yok, ağ hatası, kota aşımı (HTTP 429), 20 sn zaman aşımı, bozuk yanıt | `● Çevrimdışı yedek` |

- İki servis de `IYapayZekaServisi` arayüzünü uygular; sohbeti yöneten `AsistanServisi` hangisiyle konuştuğunu bilmez.
- Gemini'ye ulaşılamazsa uygulama **çökmez**: aynı soru, internete çıkmayan şablon servise sorulur. Yedeğe düşme nedeni
  göstergenin ipucunda görünür. 429 alınınca 1 dakika Gemini'ye istek atılmaz.
- Gemini'ye `POST {UcNokta}models/{Model}:generateContent` isteği `HttpClient` ile atılır. **Model adı ve uç nokta koda
  gömülü değildir**; exe'nin yanındaki `yapayzeka.json` dosyasından okunur (`GEMINI_MODEL` / `GEMINI_ENDPOINT` ortam
  değişkenleri dosyayı ezer). Varsayılan model `gemini-3.5-flash-lite`.
- Modele tüm sohbet değil, yalnızca **son 10 mesaj** bağlam olarak gönderilir. Sohbet **yalnızca bellekte** tutulur,
  veritabanına yazılmaz; uygulama kapanınca silinir.
- Sistem talimatı kodda değil, ayrı dosyadadır: `src/Lidya.Business/YapayZeka/Talimatlar/SistemTalimati.txt`.
  Yanına emir türleri ve komisyon gibi uygulamanın sabit kuralları (`UygulamaBilgileri.txt`) eklenir; komisyon oranı
  emir motorunun kullandığı orandan gelir.
- Testler gerçek API'ye istek atmaz: Gemini'nin başarılı yanıtı, 429, zaman aşımı, ağ hatası ve anahtar yokken yedeğe
  düşme sahte `HttpMessageHandler` (`SahteHttpIsleyici`) ile denenir.

### Portföy bağlamı

Kullanıcı kendi portföyünü sorduğunda ("Nakit oranım ne?", "En çok nerede zarardayım?") asistan, aktif simülasyonun
kısa bir **metin özetini** sistem talimatının sonuna ekler. Genel bilgi sorusunda ("Limit emri nedir?") özet
**eklenmez**; veritabanına bile gidilmez. Böylece gereksiz veri gönderilmez ve token harcanmaz.

**Simülasyon değişince sohbet sıfırlanır** (geçiş, yeni simülasyon, açık simülasyonun silinmesi): ekran temizlenir,
karşılama mesajı ve "Simülasyon değişti: <ad>" satırı gösterilir, Gemini'ye giden geçmiş silinir
(`AsistanServisi.SimulasyonDegisti`). O an beklenen cevap eski simülasyona ait olduğundan gösterilmez ve geçmişe
eklenmez. Emir taslağı hazırlandığı simülasyonu taşır; başka bir simülasyonda forma aktarılamaz
(`EmirTaslagiSonucu.FormaAktarimiDogrula`).

```
Soru ──▶ NiyetSiniflandirici ──portföy──▶ PortfoyOzetiUreticisi (aktif hesap) ──▶ talimat + özet ──▶ Gemini / yedek
                    └──────────genel────────────────────────────────────────────▶ talimat ─────────▶ Gemini / yedek
```

- **Niyet ayrımı** (`NiyetSiniflandirici`): anahtar kelimeye dayalıdır (portföy, pozisyon, bakiye, nakit, kâr, zarar,
  risk, dağılım, ne kadar, kaç adet, emirlerim...). "emir" kelimesi tek başına yetmez: "Limit emri nedir?" genel bir
  sorudur; yalnızca "emirlerim", "bekleyen emir" gibi kullanıcının kendi emirlerini soran biçimler sayılır.
- **Özetin içeriği** (`PortfoyOzetiUreticisi`): hesap adı, para birimi, nakit ve nakit oranı, toplam değer, toplam
  kâr/zarar; her pozisyon için adet, ortalama maliyet, güncel fiyat, kâr/zarar (tutar ve %), ağırlık; ABD / BIST /
  Döviz / Nakit dağılımı; en büyük pozisyonun payı; bekleyen emirler (tür, yön, adet, seviye, seviyeye uzaklık);
  son 5 işlem. **Bütün hesaplar C# tarafında yapılır**, modele hazır sayı verilir; ham fiyat serisi gönderilmez.
  Yüzdeler toplam portföy değerine (nakit dahil) göredir.
- **Yalnızca aktif simülasyon**: arayüz özeti yalnızca ekranda açık hesabın Id'siyle ister; üretici de başka hesaba
  ait emir veya işlemi süzer. Diğer simülasyonların verisi modele hiçbir zaman gitmez.
- Sistem talimatına eklenen kural: özet verildiyse cevap **yalnızca özete** dayanır, özette olmayan sayı uydurulmaz;
  yoğunlaşma ve dağılım gibi olgular anlatılabilir ama alım-satım tavsiyesi verilmez.
- Özet alınamazsa (simülasyon henüz yüklenmedi, veritabanı hatası) sohbet durmaz; modele "sayı verme" notu gider.
  Çevrimdışı yedek, özet varsa yorum yapmadan özetin kendisini gösterir.
- Portföy verisiyle üretilen cevabın başlığında **"portföy verisiyle"** yazar.

### Görsel risk cevabı

"Portföyümde risk nerede yoğunlaşıyor?" (ya da aynı hazır soru) sorulunca cevabın üstünde bir **grafik kartı**
çıkar: pozisyon ağırlıkları için halka grafik, para birimi dağılımı (TRY / USD) için çubuk grafik (DevExpress
`ChartControl`, Grafik sekmesiyle aynı tema ve rozet renkleri).

- **Hesap iş katmanında** (`RiskDagilimiHesaplayici`): her pozisyonun ağırlığı, para birimine göre dağılım (nakit
  hesabın para biriminde sayılır), en büyük pozisyonun payı. Yüzdeler toplam portföy değerine (nakit dahil) göredir.
- **Grafik ve metin aynı rakamları gösterir**: portföy özeti ile risk dağılımı tek bir anlık hesaptan üretilir
  (`PortfoyOzetiUreticisi.RiskIleUretAsync`); grafik etiketleri de, Gemini'ye giden metin de aynı nesneden okunur.
- **Gemini yalnızca yorum yazar**: rakamları değiştirmemesi ve ne yapılacağını söylememesi istenir. Cevapta
  verilmeyen bir yüzde (ör. yuvarlanmış "%33") ya da "azaltmalısın" gibi bir tavsiye varsa yorum gösterilmez,
  yerine koddan yazılmış özet konur (`RiskDagilimiMetni`).
- **Gemini'ye ulaşılamazsa** grafik yine görünür, yanında çevrimdışı özet çıkar.

### Varlık soruları: tavsiye yerine veri

"AAPL almamı önerir misin?", "Doları alsam mı?", "THYAO nasıl?" gibi bir soruda asistan **tek cümlede** tavsiye
vermediğini ve kararın kullanıcıya ait olduğunu söyler, sonra **kendisine verilen verileri** düzenli biçimde aktarır.
Uzun bir ret paragrafı yazmaz, sayı uydurmaz, fiyat tahmini yapmaz.

```
Soru ──▶ NiyetSiniflandirici ──varlık + değerlendirme──▶ VarlikOzetiUreticisi (en fazla 2 varlık) ──┐
                                   (ABD hissesi ise) ──▶ FinnhubSirketVerisiKaynagi ─────────────────┴▶ talimat + özet ──▶ Gemini / yedek
```

- **Niyet ayrımı**: mesajda bir varlık (sembol, ad ya da "Apple", "dolar", "THY", "Garanti" gibi karşılığı) geçiyor
  **ve** bir değerlendirme isteniyorsa (al, sat, alayım mı, alsam mı, önerir misin, nasıl, iyi mi...) o varlığın
  özeti eklenir. Birden fazla varlık geçerse **en fazla ikisi**. "10 adet", "2,5 lot" gibi miktar okunur.
  "yen" Japon yeni sayılır ama "yeni simülasyon" sayılmaz; "aldığım" geçmiş zaman olduğu için portföy sorusudur.
- **Varlık özeti** (`VarlikOzetiUreticisi`, hepsi C# tarafında hesaplanır):
  güncel fiyat ve günlük değişim; `FiyatGecmisi` tablosundan **son 30 günün değişimi** ve **en düşük/en yüksek**
  değeri; kullanıcının o varlıktaki **pozisyonu** (yoksa "pozisyon yok") ve o varlıktaki bekleyen emirler;
  **portföy etkisi**: belirtilen adet (yazılmadıysa 1 adet) piyasa emriyle alınırsa kur ve komisyon dahil tahmini
  maliyet, mevcut nakdin yetip yetmediği, alım sonrası portföydeki ağırlık ve nakitle alınabilecek en fazla adet.
- **Finnhub şirket verisi** (`FinnhubSirketVerisiKaynagi`, yalnızca `Piyasa.ABD`):

  | Uç | Ne alınır |
  |---|---|
  | `company-news` | Son 7 günün haberleri, en fazla 5 başlık (kaynak ve tarihiyle; yalnızca Kuzey Amerika şirketleri) |
  | `stock/recommendation` | Analist tavsiye eğilimi: en yeni dönemde kaç güçlü al / al / tut / sat / güçlü sat |
  | `stock/metric` | Temel veriler: F/K, 52 hafta en yüksek / en düşük (tarihleriyle) |

  Anahtar yine `FINNHUB_API_KEY`'den okunur. Uç başına **30 dakikalık önbellek**, kendi **hız sınırlayıcısı**
  (`DakikalikHizSinirlayici`, 429'da 1 dk bekleme). Hata **fırlatılmaz**: her uç `UcSonucu<T>` ile ya veriyi ya da
  "alınamadı (neden)" döndürür; asistan o veri için "bu veriye ulaşamadım" der, uygulama çökmez.
- **Analist verisi asistanın görüşü değildir**: özette ve cevapta kaynak ve dönem her zaman birlikte yazılır
  ("Finnhub, 01.11.2026"). Haber başlıkları yorumlanmaz, olumlu/olumsuz diye etiketlenmez.
- **BIST ve döviz**: bu uçlar yoktur, hiç istek atılmaz. Yalnızca fiyat geçmişi ve portföy verisi kullanılır;
  özet bu verilerin eksik olduğunu açıkça yazar ve asistan bunu kullanıcıya söyler.
- **Arayüz**: Asistan sekmesindeki **"Seçili varlığı değerlendir"** düğmesi, sağ paneldeki emir formunda seçili
  varlık için özet + haber + analist görünümünü tek seferde getirir. Haber başlıkları ayrı bir balonda kaynak ve
  tarihleriyle listelenir. Veri çekilirken bekleme balonu **"Veriler getiriliyor..."**, model çağrılırken
  "Asistan yazıyor..." der; şirket verisi veritabanı kilidi alınmadan çekildiği için arayüz ve fiyat akışı donmaz.
- Testler gerçek API'ye istek atmaz: başarılı yanıt, 429, hız sınırı, boş haber listesi, ağ/JSON hatası, anahtar
  yokluğu ve BIST/döviz varlığında isteğin atlanması `SahteHttpIsleyici` ile denenir.

### Görünüm kartı (koddan hesaplanır, yapay zeka üretmez)

"Seçili varlığı değerlendir" ya da bir varlık sorusu, asistanın cevabından önce bir **Görünüm kartı** gösterir.
Karttaki **her değer C# tarafında hesaplanır** (`GorunumKartiHesaplayici`, saf fonksiyonlar); yapay zekanın işi yalnızca
bu değerleri Türkçe açıklamaktır. Model kendi yönlü tahminini eklemez: "analistler şöyle bekliyor" diyebilir,
"bence yükselir" diyemez (sistem talimatında kural).

| Bölüm | Varlıklar | Nasıl hesaplanır |
|---|---|---|
| **Analist görünümü** | Yalnızca ABD | Finnhub `stock/recommendation`. "Al + güçlü al" toplamın yarısından fazlaysa **Olumlu ▲**, "sat + güçlü sat" yarısından fazlaysa **Olumsuz ▼**, aksi hâlde **Karışık**. Ham sayılar, oranlar ve "Kaynak: Finnhub, <dönem>" |
| **Fiyat hedefi** | Yalnızca ABD | Finnhub `stock/price-target` konsensüs (ortalama) hedefi; güncel fiyata göre % fark ve ▲/▼, hedef aralığı, kaynak ve tarih |
| **Teknik görünüm** | Hepsi | `FiyatGecmisi`'nden: 30 günlük değişim, dönem en düşük/en yüksek, fiyatın aralıktaki konumu (alt / orta / üst üçte bir), 20 ve 50 günlük basit hareketli ortalama ve fiyatın bunlara göre yeri. Not: *"Geçmiş veriden hesaplanmıştır; aritmetiktir, tahmin değildir."* |

- Kartın altında sabit uyarı: *"Analist beklentileri bir tahmindir, gerçekleşme garantisi yoktur. Bu kart bilgi
  amaçlıdır, yatırım tavsiyesi değildir."*
- **BIST ve döviz**: analist ve fiyat hedefi bölümleri "bu varlık için veri yok" der; yalnızca teknik görünüm hesaplanır.
- **Eksik veri uydurulmaz**: hareketli ortalama için yeterli günlük kapanış yoksa "Yetersiz veri (N günlük kapanış var,
  20 gerekli)" yazar; geçmiş 30 günden kısaysa değişimin yanında "yalnızca N günlük geçmiş var" notu çıkar.
- **Fiyat hedefi ucu Finnhub'ın ücretsiz planında kapalıdır (HTTP 403)**. Kart bunu hata olarak değil, sakin bir not
  olarak gösterir: *"Fiyat hedefi: Finnhub ücretsiz planında kapalı."* (analist ucu kapalı olsaydı o da aynı şekilde).
  Ücretli bir anahtarla kod değişmeden çalışır. Ayrıntı: [Ücretsiz API sınırları](#ücretsiz-api-sınırları).
- Günlük kapanış = o günün son kaydı; bugün henüz kapanmadığı için ortalamaya girmez. 50 günlük ortalama için
  günlük fiyat geçmişi **60 iş günü** doldurulup saklanır (fiyat grafiğinin "30 gün" görünümü yine son 30 iş günüdür).
  ABD hisselerinde Finnhub mum verisi ücretsiz planda kapalı olduğundan geçmiş yalnızca uygulama açıkken birikir;
  bu yüzden ABD hisselerinde ortalamalar ilk günlerde "yetersiz veri" gösterir.
- Ekrandaki kart (`GorunumKartiKontrolu`) ile modele giden metin **aynı satırlardan** (`GorunumKartiMetni`) üretilir;
  ikisi asla farklı sayı göstermez. Kart ve mesaj balonu ortak `SohbetOgesi` atasından türer.

### Doğal dille emir

Kullanıcı Asistan sekmesine serbest bir cümle yazar (ör. **"AAPL'yi 340 dolardan 5 adet al"**, **"THYAO 280'in altına
düşerse 10 adet sat"**); "Emir ver" şeridinde hazır örnekler de vardır.

1. **Niyet**: `NiyetSiniflandirici.EmirNiyetiMi` emir kipini ("al", "sat", "satın al", "emir ver") tanır; soru
   biçimleri ("AAPL alayım mı?", "Limit emri nasıl verilir?") emir sayılmaz.
2. **Ayıklama (yapay zeka)**: Gemini'den serbest metin değil, **yalnızca şemaya uyan JSON** istenir
   (`responseSchema`, sıcaklık 0): `sembol`, `yon` (Al/Sat), `emirTuru` (Piyasa/Limit/Stop), `adet`, `fiyat`. Fiyat yoksa
   Piyasa; "şu fiyattan", "düşerse al", "çıkarsa sat" Limit; "düşerse sat", "çıkarsa al" Stop; belirsizse boş.
   Gemini'ye ulaşılamazsa çevrimdışı yedek aynı JSON'u kurallarla üretir (`KuralTabanliEmirAyiklayici`).
3. **Doğrulama (tamamen C#, modele güvenilmez)**: `EmirTaslagiAyiklayici.Dogrula` sembolün katalogda olduğunu
   (yoksa mevcut sembolleri önerir), eksik alanları, Piyasa emrinde fiyat olmadığını, Limit/Stop'ta fiyat olduğunu
   kontrol eder. Adet ve fiyat kuralları yeniden yazılmaz: `EmirTaslagi.EmirOlustur` türüne göre **doğru alt sınıfı**
   (`PiyasaEmri` / `LimitEmri` / `StopEmri`) üretir, Domain constructor'ları kontrol eder. Bir şey tutmazsa emir
   oluşturulmaz; asistan neyi anlamadığını **soru** olarak sorar.
4. **Onay**: `EmirMotoru.TahminEtAsync` kaydetmeden tahmini tutarı hesaplar; asistan Türkçe özetler
   ("AAPL için limit alış emri: 5 adet, 340,00 USD. Tahmini maliyet … TRY (komisyon dahil). Onaylıyor musun?") ve
   nakit yetmiyorsa uyarır. Taslak, sohbet balonundan ayrı **onay düğmeli bir kartta** görünür. "Onayla" yalnızca emir
   formunu doldurur; emri kullanıcı **"Emir ver"** düğmesiyle kendisi verir. Asistanın emir kaydetme yolu yoktur
   (`EmirOrtami` yalnızca tahmin verir); testler onaysız hiçbir emrin veritabanına yazılmadığını doğrular.

### Gemini anahtarını tanımlama

1. [Google AI Studio](https://aistudio.google.com/apikey) üzerinden ücretsiz bir API anahtarı alın.
2. Anahtarı **`GEMINI_API_KEY`** ortam değişkenine yazın. Anahtar koda, `yapayzeka.json`'a veya repoya **yazılmaz**;
   istekte URL'ye değil `x-goog-api-key` başlığına konur, hata mesajlarında maskelenir.

   ```powershell
   setx GEMINI_API_KEY "<anahtarınız>"     # kalıcı; sonra Visual Studio'yu / terminali yeniden açın
   ```

3. Uygulamayı açın; Asistan sekmesinin sağ üstünde `● Gemini` görünmelidir. Anahtar yoksa `● Çevrimdışı yedek` yazar
   ve asistan hazır sorulara şablon cevaplarla yanıt verir.

### Neden tavsiye vermiyor?

- Uygulama bir **eğitim simülatörüdür**; gerçek para ve gerçek alım-satım yoktur. Asistanın görevi kavramları
  açıklamaktır, karar vermek değil.
- Dil modelleri piyasayı bilemez ve kendinden emin görünen yanlış cevaplar üretebilir. "Şunu al/sat" ya da
  "yarın yükselir" gibi bir cevap, öğrenciyi yanlış yönlendirebilecek bir **yatırım tavsiyesi** olur; bu da hem
  sorumluluk hem de mevzuat açısından (yatırım danışmanlığı lisans gerektirir) uygun değildir.
- Bu yüzden kural iki yerde uygulanır: sistem talimatı modele tavsiye ve fiyat tahminini yasaklar; çevrimdışı yedek de
  "almalı mıyım", "yükselir mi" gibi sorulara tek cümlede "tavsiye veremem, karar sana ait" der. Arayüzde sabit not:
  *"Yapay zeka yatırım tavsiyesi vermez. Eğitim amaçlıdır."*
- Ret tek cümledir; ardından kullanıcıya **karar vermesi için gereken veriler** (fiyat, dönemsel değişim, pozisyon,
  tahmini maliyet, kaynaklı analist görünümü, haberler) aktarılır. Yani asistan "yapamam" deyip bırakmaz, ama kararı
  da kullanıcının yerine vermez.

## Kurulum ve çalıştırma

### Gereksinimler

- Windows 10/11, **.NET 10 SDK** (Visual Studio 2022/2026 ile birlikte gelir)
- Arayüz (`Lidya.UI`) için **DevExpress WinForms 26.1** ve bir **DevExpress lisans anahtarı** (30 günlük deneme
  yeterli).
  - **NuGet paketleri** (`DevExpress.Win.Grid`, `DevExpress.Win.Charts` 26.1.6) **nuget.org'dan** indirilir; yerel DevExpress
    paket kaynağı kullanılmadan, yalnızca nuget.org ve boş paket önbelleğiyle `dotnet restore`'un çalıştığı denendi
    (11.12.2026). Ayrı bir paket kaynağı tanımlamak gerekmez.
  - Ancak **derleme için lisans anahtarı gerekir**: DevExpress, anahtarı olmayan makinede derlerken uyarı ya da hata
    verir (DX1000/DX1001). Yani DevExpress anahtarı olmayan bir değerlendirici **arayüz projesini derleyemez**.
  - En kolayı: [DevExpress deneme sürümünü](https://www.devexpress.com/products/try/) indirip **Unified Installer** ile
    kurun ve DevExpress hesabınızla giriş yapın; anahtar otomatik kaydedilir
    (`%AppData%\DevExpress\DevExpress_License.txt`). Yalnızca NuGet kullanılacaksa anahtar elle kaydedilir:
    [License Key for DevExpress Products](https://docs.devexpress.com/GeneralInformation/405494).
  - Deneme sürümünde açılışta "About DevExpress" penceresi çıkar ve derlemede DX1000 uyarısı görünür; ikisi de normaldir.
- Domain, Data, Business, testler ve konsol demosu DevExpress'e **bağlı değildir**; DevExpress olmadan da derlenip
  çalışır (aşağıdaki komutlara bakın).

### Derleme, test ve çalıştırma

```bash
git clone https://github.com/Hasankr-27/lidya.git
cd lidya
dotnet build                                   # tüm çözüm (arayüz dahil; DevExpress lisansı gerekir)
dotnet test                                    # xUnit testleri; gerçek API'ye istek atmaz
dotnet run --project Lidya.UI           # DevExpress arayüzü
```

Visual Studio'da `Lidya.sln`'i açıp **Lidya.UI**'yi başlangıç projesi yapın ve F5'e basın.

DevExpress olmadan (yalnızca iş katmanı, testler ve konsol demosu):

```bash
dotnet test tests/Lidya.Tests
dotnet run --project src/Lidya.ConsoleDemo
```

İlk açılışta veritabanı yoksa oluşturulur (migration'lar + 15 varlık) ve başlangıç bakiyesi sorulur. API anahtarı
gerekmez: anahtarlar tanımlı değilse ABD hisseleri simülasyondan gelir, asistan **Çevrimdışı yedek** ile çalışır.

### Ortam değişkenleri (hepsi isteğe bağlı)

| Değişken | Ne işe yarar | Tanımlı değilse |
|---|---|---|
| `GEMINI_API_KEY` | Asistanın Google Gemini'yi kullanması (bkz. [Gemini anahtarını tanımlama](#gemini-anahtarını-tanımlama)) | Asistan **Çevrimdışı yedek** ile şablon cevap verir |
| `FINNHUB_API_KEY` | ABD hisselerinin gerçek fiyatı, şirket haberleri ve analist verisi (bkz. [Finnhub anahtarını tanımlama](#finnhub-anahtarını-tanımlama)) | ABD hisseleri simülasyondan gelir, şirket verisi gösterilmez |
| `PORTFOYSIM_AYKIRI_ESIK` | Aykırı fiyat eşiği, oran olarak (ör. `0.15` = %15). Bir önceki geçerli fiyattan bundan fazla sapan tek fiyat reddedilir | `0.10` (%10); geçersiz değer de %10 sayılır |
| `PORTFOYSIM_TUR_DAKIKASI` | Fiyat akışında bir turun (3 sn) kaç dakikalık piyasa zamanı sayılacağı. Ondalıklı olabilir; virgül de nokta da kabul edilir (`0,05` = `0.05`). Demo hızı buradan artırılır (ör. `5` → 1 tur = 5 dk, gerçeğin 100 katı); oynaklık √(tur dakikası / 480) ile ölçeklenir (ABD ~%1,5, BIST ~%2,5, döviz ~%0,5 günlük sapma) | `0,05` (gerçek zaman: zamanlayıcı aralığı 3000 ms / 60 000); geçersiz değer (0 ve altı, 480 üstü, sayı değil) de `0,05` sayılır |
| `GEMINI_MODEL`, `GEMINI_ENDPOINT` | `yapayzeka.json`'daki model adını / uç noktayı ezer | Dosyadaki değer kullanılır |

Windows'ta kalıcı tanımlamak için `setx AD "değer"` yazıp Visual Studio'yu / terminali yeniden açın.

### Dosyalar ve sorun giderme

- `portfoysim.db` (SQLite veritabanı) ve `portfoysim.log` (yedeğe düşme, aykırı fiyat, otomatik iptal edilen emirler)
  **exe'nin yanında** oluşur (`Lidya.UI/bin/Debug/net10.0-windows/`). İkisi de repoya girmez. Günlük dosyası
  1 MB'ı geçince `portfoysim.log.1` adıyla yedeklenip yeniden başlar (en fazla bir eski dosya tutulur).
- Veritabanı dosyası bozuksa uygulama çökmez: dosyanın yerini ve ne yapılabileceğini Türkçe anlatır, **"Yeni
  veritabanı oluşturulsun mu?"** diye sorar. Evet denirse eski dosya `portfoysim.bozuk-<tarih>.db` adıyla kenara alınır
  (silinmez) ve uygulama boş bir veritabanıyla açılır.
- `baslangic-fiyatlari.json` (BIST başlangıç fiyatları) hem `dotnet build` hem `dotnet publish` çıktısında exe'nin yanına
  kopyalanır. Uygulama açılışta okuduğu dosyanın yolunu ve fiyatlarını `portfoysim.log`'a yazar. Bu satır yoksa ya da
  "bulunamadı" yazıyorsa çalıştırılan exe eski bir derlemedir veya dosya yanında değildir. Başka bir klasöre kurmak için
  `dotnet publish Lidya.UI -c Release -o <klasör>` yeterlidir; bu çıktıda veritabanı, günlük ve tercih dosyası olmadığı
  için kopyalama bunların üzerine yazmaz.

### Kurulum paketi (Lidya-Setup.exe)

.NET kurulu olmayan bir bilgisayar için Inno Setup 6 ile kurulum paketi üretilir. Betik depodadır
(`kurulum/Lidya.iss`); yayın klasörü ve üretilen `Lidya-Setup.exe` depoya girmez.

```bash
dotnet publish Lidya.UI -c Release -r win-x64 --self-contained true -p:Version=1.0.0 -o kurulum/yayin
"%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" kurulum\Lidya.iss   # → kurulum\cikti\Lidya-Setup.exe
```

- Kurulum yeri `%LOCALAPPDATA%\Programs\Lidya`, yönetici izni istemez. Uygulama veritabanını ve günlüğü exe'nin
  yanına yazdığı için Program Files kullanılmaz.
- Başlat menüsü ve (isteğe bağlı) masaüstü kısayolu, kaldırıcı, Türkçe kurulum ekranları, sürüm 1.0.0.
- Pakette veritabanı, günlük, yedek ve API anahtarı yoktur; yeni kurulum boş veritabanıyla başlar. Anahtarlar
  ortam değişkenlerinden okunur (bkz. [Ortam değişkenleri](#ortam-değişkenleri-hepsi-isteğe-bağlı)).
- Kaldırıcı, uygulamanın sonradan oluşturduğu `portfoysim.db`, günlük ve tercih dosyasını silmez (veri kaybı olmasın).

### Konsol demosu

Demo veritabanıyla çalışır: ilk çalıştırmada hesap açar, 100.000 TRY yatırır, THYAO piyasa ve AAPL
limit alış emri verir; simüle fiyat limite inince emir gerçekleşir (USD tutar TRY'ye çevrilir). Sonra
oturumu kapatıp yeniden açar ve portföyün veritabanından aynen okunduğunu gösterir. Sonraki
çalıştırmalarda mevcut hesap gösterilir; baştan başlamak için `portfoysim.db` dosyasını silin.

Veritabanı şeması `src/Lidya.Data/Migrations` altındadır. Modelde değişiklik yapınca:

```bash
dotnet ef migrations add MigrationAdi --project src/Lidya.Data
```

### Gizli bilgiler

API anahtarı, parola ve bağlantı bilgileri repoya **girmez**. `.env` ve `appsettings.Development.json`
dosyaları `.gitignore` ile hariç tutulur. Finnhub anahtarı yalnızca `FINNHUB_API_KEY`, Gemini anahtarı yalnızca
`GEMINI_API_KEY` ortam değişkeninden okunur (bkz. [Finnhub anahtarını tanımlama](#finnhub-anahtarını-tanımlama),
[Gemini anahtarını tanımlama](#gemini-anahtarını-tanımlama)); TCMB ve Frankfurter anahtar istemez.
`yapayzeka.json` yalnızca model adı ve uç noktayı içerir, anahtar içermez.

## Test

`tests/Lidya.Tests` altında **433 xUnit testi** vardır (12.12.2026 itibarıyla hepsi başarılı).
Testler DevExpress'e bağlı değildir ve **gerçek API'ye istek atmaz**: HTTP yanıtları `SahteHttpIsleyici` ile taklit
edilir, veritabanı testleri bellekte açılan SQLite ile çalışır.

```bash
dotnet test                              # tüm çözüm (arayüzü de derler; DevExpress lisansı gerekir)
dotnet test tests/Lidya.Tests     # yalnızca test projesi; DevExpress gerekmez
```

Kapsanan başlıca konular:

| Konu | Örnek test dosyaları |
|---|---|
| Emir koşulları ve emir motoru | `EmirMotoruTestleri`, `EmirKayitTestleri`, `ZehirliEmirTestleri`, `HataYonetimiTestleri` |
| Portföy, bakiye, kur çevirisi | `FiyatVePortfoyTestleri`, `PortfoyOzetiTestleri` |
| Veritabanı, CRUD, simülasyonlar | `VeriTabaniTestleri`, `ServisCrudTestleri`, `SimulasyonYonetimiTestleri`, `VeritabaniKurtariciTestleri` |
| Veri kaynakları | `TcmbKurServisiTestleri`, `FrankfurterKurServisiTestleri`, `FinnhubFiyatSaglayiciTestleri`, `DovizFiyatSaglayiciTestleri`, `VeriKaynaklariTestleri`, `KapaliUcTestleri`, `AykiriFiyatTestleri` |
| Fiyat geçmişi ve görünüm kartı | `FiyatGecmisiTestleri`, `GecmisDoldurmaTestleri`, `GorunumKartiTestleri` |
| Yapay zeka | `GeminiServisiTestleri`, `AsistanTestleri`, `PortfoyAsistaniTestleri`, `VarlikAsistaniTestleri`, `SirketVerisiTestleri` |
| Doğal dille emir | `DogalDilEmirTestleri`, `DogalDilEmirOnayTestleri` (onaysız hiçbir emrin kaydedilmediği dahil) |

## Proje yapısı

```
lidya/
├── Lidya.sln
├── Lidya.UI/              # DevExpress WinForms arayüzü (AnaForm, Asistan paneli, diyaloglar)
│   └── Sunum/             # Domain nesnelerini grid satırlarına çeviren yardımcılar
├── src/
│   ├── Lidya.Domain/      # Modeller, Emirler (Piyasa/Limit/Stop), Enums, Exceptions
│   ├── Lidya.Data/        # Baglam (DbContext), Depolar (generic depo), Migrations
│   ├── Lidya.Business/    # Fiyat, Kur, Motor, Portfoy, Servisler, Gecmis, Gorunum, Sirket, YapayZeka
│   └── Lidya.ConsoleDemo/ # Konsol demosu
├── tests/
│   └── Lidya.Tests/       # xUnit testleri
└── docs/                  # Ekran görüntüleri
```

## Yapay zeka kullanım beyanı

Dönem projesi yönergesi gereği, projede yapay zekanın iki ayrı şekilde kullanıldığını beyan ederim:

1. **Geliştirme aracı olarak (kod yardımı):** Projenin geliştirilmesinde yapay zeka kod yardımcısı
   **Claude Code** (Anthropic) kullanılmıştır. Sınıf tasarımı, kod yazımı, hata ayıklama, testlerin yazılması,
   kalite/güvenlik taramaları ve bu README'nin hazırlanmasında destek alınmıştır. Yapay zekanın katkısı olan
   commit'lerin mesajında `Co-Authored-By: Claude` satırı bulunur. Her değişiklikten sonra çözüm derlenmiş ve
   testler çalıştırılmıştır.
2. **Uygulamanın bir özelliği olarak:** Asistan sekmesi **Google Gemini API**'sini kullanır (anahtar yoksa internete
   çıkmayan çevrimdışı yedek). Asistan **alım-satım tavsiyesi vermez**; finans kavramlarını açıklar, aktif simülasyonun
   verilerini özetler (bkz. [Yapay zeka](#yapay-zeka)). Görünüm kartındaki sayılar yapay zekayla değil, C# koduyla
   hesaplanır.

## Lisans ve akademik not

Bu repo, Nesne Tabanlı Programlama dersi için hazırlanmış **bireysel bir dönem projesidir**. Ayrı bir lisans dosyası
yoktur; kod eğitim ve değerlendirme amacıyla paylaşılmıştır.

- Uygulama gerçek alım-satım yapmaz; gösterilen fiyatlar ve asistanın cevapları **yatırım tavsiyesi değildir**.
- DevExpress bileşenleri DevExpress'in kendi lisansına tabidir; projede **deneme lisansı** kullanılmıştır ve
  DevExpress kütüphaneleri repoya eklenmemiştir.
- TCMB, Finnhub ve Google Gemini verileri kendi kullanım koşullarına tabidir; API anahtarları repoda yer almaz.
