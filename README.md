# PortfolioSim — Portföy ve Emir Simülatörü

Nesne Tabanlı Programlama dersi dönem projesi (bireysel).

PortfolioSim, **gerçek para kullanmayan** bir borsa simülatörüdür. Kullanıcı sanal bir hesapla
piyasa, limit ve stop emirleri verir; fiyat emrin koşuluna ulaşınca emir otomatik gerçekleşir,
bakiye ve portföy güncellenir.

> ⚠️ Bu uygulama bir **simülasyondur**. Gerçek alım-satım yapmaz ve **yatırım tavsiyesi değildir**.

## Özellikler

- Üç emir türü: **piyasa** (hemen), **limit** (alışta fiyat limite inince, satışta limite çıkınca), **stop** (satışta fiyat stopun altına düşünce, alışta stopun üstüne çıkınca).
- Varlıklar (kripto yok): **ABD hisseleri** (AAPL, MSFT, NVDA, TSLA, AMZN — USD), **BIST hisseleri** (THYAO, GARAN, ASELS, EREGL, BIMAS — TRY) ve **döviz çiftleri** (USDTRY, EURTRY, GBPTRY, CHFTRY, JPYTRY).
- Her hesabın tek para birimi var (varsayılan TRY); emir maliyeti ve portföy değeri kur servisiyle hesap para birimine çevrilir.
- Hesap bakiyesi ve pozisyon (adet, ortalama maliyet) takibi, isteğe bağlı komisyon; yetersiz bakiye veya pozisyonda emir iptal edilir.
- Portföy özeti: pozisyonların güncel değeri ve kâr/zararı.
- Döviz kurları **Frankfurter** üzerinden TCMB'nin günlük referans kurlarından gelir; hisseler simülasyondur (bkz. [Veri kaynakları](#veri-kaynakları)). Gerçek kaynak hata verirse uygulama simülasyona düşer.
- SQLite veritabanında hesap, varlık, pozisyon, emir ve işlem kayıtları.
- xUnit ile otomatik testler ve konsol demosu.

### Yol haritası
- [x] Gerçek döviz kurları (Frankfurter / TCMB günlük referans kuru)
- [ ] Gerçek hisse fiyatları (ABD ve BIST şimdilik simülasyon)
- [ ] DevExpress Windows Forms arayüzü
- [ ] Yapay zeka özeti/açıklaması (alım-satım tavsiyesi vermez)

## Teknolojiler

| Alan | Kullanılan |
|---|---|
| Dil / platform | C#, .NET 10 |
| Veritabanı | SQLite + Entity Framework Core 10 |
| Test | xUnit |
| Arayüz (planlanan) | DevExpress WinForms |
| Sürüm kontrolü | Git, GitHub |

## Veri kaynakları

> ⚠️ Uygulama **gerçek alım-satım yapmaz**; emirler, bakiye ve portföy tamamen sanaldır. Gösterilen fiyatlar
> yatırım kararı için kullanılmamalıdır ve **yatırım tavsiyesi değildir**.

| Varlık | Kaynak | Açıklama |
|---|---|---|
| **Döviz** (USDTRY, EURTRY, GBPTRY, CHFTRY, JPYTRY) | **Frankfurter** günlük referans kuru + **simüle gün içi hareket** | Kur, Türkiye Cumhuriyet Merkez Bankası'nın (TCMB) günlük gösterge kurudur. Bu kur simülasyonun başlangıç fiyatı yapılır; gün içindeki dalgalanma rastgele yürüyüşle bu kurun etrafında üretilir. |
| **ABD hisseleri** (AAPL, MSFT, NVDA, TSLA, AMZN) | Tamamen **simülasyon** | Örnek başlangıç değerlerinden rastgele yürüyüş; gerçek fiyat değildir. |
| **BIST hisseleri** (THYAO, GARAN, ASELS, EREGL, BIMAS) | Tamamen **simülasyon** | Örnek başlangıç değerlerinden rastgele yürüyüş; gerçek fiyat değildir. |
| **Kur çevirisi** (örn. AAPL USD → TRY hesap) | Önce Frankfurter günlük kuru, alınamazsa simülasyon | `YedekliKurServisi` |

**Frankfurter ayrıntıları**

- Ücretsiz, API anahtarı gerekmez: `https://api.frankfurter.dev`.
- Kullanılan uç: `GET /v2/providers/tcmb/rate/{birim}/try` (USD, EUR, GBP, CHF, JPY için birer istek).
  Örnek yanıt: `{"date":"2026-11-27","base":"USD","quote":"TRY","rate":50.63215}`.
- **TCMB sağlayıcısı** Frankfurter dokümanından doğrulandı ([frankfurter.dev/providers/tcmb](https://frankfurter.dev/providers/tcmb/)).
  Sağlayıcı seçimi yalnızca **v2** API'de var; v1 `latest` ucu (`?base=` / `?symbols=`) sağlayıcı seçemez ve ECB'nin harmanlanmış kurunu verir.
- JPY kuru **1 JPY** başınadır.
- Bunlar **anlık değil, günlük referans kurlarıdır**. TCMB iş günlerinde yayınlar; hafta sonu ve tatilde son iş gününün kuru döner.
- Bu yüzden kurlar **günde bir kez** çekilir: bellekte ve veritabanındaki `Kurlar` tablosunda saklanır, aynı gün tekrar istek atılmaz
  (uygulama gün içinde kapatılıp açılsa da). Gün, UTC tarihine göre belirlenir.
- Ağ hatası, zaman aşımı (10 sn), HTTP hatası veya bozuk yanıtta `KurBulunamadiException` fırlar; döviz fiyatı ve kur çevirisi
  simülasyona düşer. Hangi sembolün hangi kaynaktan geldiği `BilesikFiyatSaglayici.Gunluk` / `KullanilanKaynaklar`'da görülür.

## Mimari (katmanlı)

```
PortfolioSim.ConsoleDemo ──▶ PortfolioSim.Business ──▶ PortfolioSim.Data ──▶ PortfolioSim.Domain
PortfolioSim.Tests ────────▶ Business, Data, Domain
(PortfolioSim.UI — daha sonra eklenecek, yalnızca Business'ı çağıracak)
```

| Katman | Görevi |
|---|---|
| `PortfolioSim.Domain` | Sınıflar, enum'lar, özel exception'lar. Başka katmana bağımlı değil. |
| `PortfolioSim.Data` | EF Core `PortfolioSimContext`, migration'lar, generic depo (repository) sınıfları. |
| `PortfolioSim.Business` | İş mantığı: fiyat sağlayıcılar (simüle, döviz, bileşik), kur servisleri (Frankfurter, yedekli, simüle), `EmirMotoru`, `PortfoyHesaplayici`, CRUD servisleri. |
| `PortfolioSim.Tests` | xUnit testleri (emir koşulları, bakiye, veritabanı eşlemesi). |
| `PortfolioSim.ConsoleDemo` | Konsolda kısa demo akışı. |

## Kullanılan OOP kavramları

| Kavram | Nerede |
|---|---|
| Soyut sınıf | `Emir`, `KurServisiTemel` (şablon metod), `PortfoySimException` |
| Kalıtım ve çok biçimlilik | `PiyasaEmri`, `LimitEmri`, `StopEmri`; her biri `KosulSaglandiMi` metodunu kendi kuralıyla yazar. `SabitKurServisi` ve `SimuleKurServisi` kuru farklı yerden alır |
| Arayüz (interface) | `IFiyatSaglayici` (`SimuleFiyatSaglayici`, `BilesikFiyatSaglayici`), `IKurServisi`, `IVeriDeposu<T>` |
| Generic yapılar | `IVeriDeposu<T>`, `VeriDeposu<T>`, `List<T>`, `Dictionary<K,V>`, `Task<T>` |
| Kapsülleme | `private set` property'ler; `Hesap.Bakiye` yalnızca `ParaYatir`/`ParaCek` ile değişir; pozisyon listesi `IReadOnlyList` olarak açılır |
| Özel exception | Ortak atası `PortfoySimException` olan `YetersizBakiyeException`, `YetersizPozisyonException`, `GecersizEmirException`, `KurBulunamadiException` |
| İstisna yönetimi | `EmirMotoru` içinde `try/catch`; hatalı emir iptal edilir, diğerleri işlenmeye devam eder |
| Katmanlı mimari | Domain / Data / Business ayrımı |

## Veritabanı

SQLite + Entity Framework Core. Uygulama açılışında (`PortfoySimOturumu`) `VeriTabaniBaslatici`
çalışır: bekleyen migration'ları uygular ve `VarlikKatalogu`'ndaki 15 varlıktan eksik olanları ekler
(tekrar çalıştırınca çoğaltmaz). Veritabanı dosyası `portfoysim.db`'dir ve repoya girmez.

### Tablolar

| Tablo | Önemli sütunlar | Not |
|---|---|---|
| **Hesaplar** | `Ad`, `ParaBirimi` (varsayılan TRY), `Bakiye` | Bakiye hesap para birimindedir |
| **Varliklar** | `Sembol` (benzersiz), `Ad`, `Tur`, `Piyasa`, `ParaBirimi` | Fiyat saklanmaz, sağlayıcıdan gelir |
| **Pozisyonlar** | `HesapId`, `VarlikId`, `Adet`, `OrtalamaMaliyet` | Maliyet hesap para biriminde; (HesapId, VarlikId) benzersiz |
| **Emirler** | `HesapId`, `VarlikId`, `Yon`, `Adet`, `Durum`, `OlusturmaZamani`, `EmirTuru`, `LimitFiyati`, `StopFiyati` | Üç emir türü tek tabloda (TPH), `EmirTuru`: Piyasa / Limit / Stop |
| **Kurlar** | `ParaBirimi` (benzersiz), `TlKarsiligi`, `KurTarihi`, `CekilmeZamani`, `Kaynak` | Günlük kur önbelleği; her para birimi için tek kayıt, her gün güncellenir |
| **Islemler** | `EmirId`, `HesapId`, `VarlikId`, `Yon`, `Adet`, `Fiyat`, `Tutar`, `Komisyon`, `Zaman` | `Fiyat` varlığın, `Tutar` ve `Komisyon` hesabın para biriminde |

### İlişkiler

```
Hesaplar 1───* Pozisyonlar *───1 Varliklar
Hesaplar 1───* Emirler     *───1 Varliklar
Hesaplar 1───* Islemler    *───1 Varliklar
Emirler  1───* Islemler
```

- Hesap silinirse pozisyonları da silinir; ama açık pozisyonu veya emir geçmişi olan hesabı servis silmez.
- Emir, işlem veya pozisyonda kullanılan varlık ve gerçekleşmiş emir silinemez (geçmiş korunur).
- Enum'lar okunabilir metin, para/fiyat alanları `decimal` (18,4), zamanlar UTC saklanır.
- Bir emrin gerçekleşmesi (emir durumu, bakiye, pozisyon, işlem kaydı) tek transaction'da yazılır.

### Migration'lar (3 adet)

| Migration | İçerik |
|---|---|
| `IlkMigration` | Beş tablonun ilk hâli |
| `ParaBirimiVePiyasa` | Hesap ve varlığa para birimi, varlığa piyasa, işleme tutar ve komisyon; varlıktan fiyat sütunu kaldırıldı |
| `KurOnbellegi` | Günlük kurlar için `Kurlar` tablosu |

## Kurulum ve çalıştırma

Gereksinimler: Visual Studio ve .NET 10 SDK.

```bash
git clone https://github.com/Hasankr-27/portfolio_sim.git
cd portfolio_sim
dotnet build
dotnet test
dotnet run --project src/PortfolioSim.ConsoleDemo
```

Demo veritabanıyla çalışır: ilk çalıştırmada hesap açar, 100.000 TRY yatırır, THYAO piyasa ve AAPL
limit alış emri verir; simüle fiyat limite inince emir gerçekleşir (USD tutar TRY'ye çevrilir). Sonra
oturumu kapatıp yeniden açar ve portföyün veritabanından aynen okunduğunu gösterir. Sonraki
çalıştırmalarda mevcut hesap gösterilir; baştan başlamak için `portfoysim.db` dosyasını silin.

Veritabanı şeması `src/PortfolioSim.Data/Migrations` altındadır. Modelde değişiklik yapınca:

```bash
dotnet ef migrations add MigrationAdi --project src/PortfolioSim.Data
```

## Gizli bilgiler

API anahtarı, parola ve bağlantı bilgileri repoya **girmez**. `.env` ve `appsettings.Development.json`
dosyaları `.gitignore` ile hariç tutulur.

## Yapay zeka kullanımı

Bu projenin geliştirilmesinde yapay zeka kod yardımcısı (Claude Code) kullanılmıştır; sınıf tasarımı,
kod yazımı ve testlerde destek alınmıştır. Uygulamaya eklenecek yapay zeka özelliği alım-satım tavsiyesi
vermez, yalnızca portföy ve işlemleri özetleyip açıklar.
