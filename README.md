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
- Fiyat kaynağı değiştirilebilir: şimdilik rastgele yürüyüşle üretilen **simüle fiyat** (seed ile tekrarlanabilir); gerçek kaynak hata verirse simülasyona düşen bileşik sağlayıcı.
- SQLite veritabanında hesap, varlık, pozisyon, emir ve işlem kayıtları.
- xUnit ile otomatik testler ve konsol demosu.

### Yol haritası
- [ ] Gerçek fiyat ve kur kaynakları (Finnhub, Frankfurter)
- [ ] DevExpress Windows Forms arayüzü (deneme sürümü Kasım ortasında kurulacak)
- [ ] Yapay zeka özeti/açıklaması (alım-satım tavsiyesi vermez)

## Teknolojiler

| Alan | Kullanılan |
|---|---|
| Dil / platform | C#, .NET 10 |
| Veritabanı | SQLite + Entity Framework Core 10 |
| Test | xUnit |
| Arayüz (planlanan) | DevExpress WinForms |
| Sürüm kontrolü | Git, GitHub |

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
| `PortfolioSim.Business` | İş mantığı: fiyat sağlayıcılar, kur servisleri, `EmirMotoru`, `PortfoyHesaplayici`. |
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

SQLite tabloları: **Hesaplar**, **Varliklar**, **Pozisyonlar**, **Emirler**, **Islemler**.

```
Hesaplar 1───* Pozisyonlar *───1 Varliklar
Hesaplar 1───* Emirler     *───1 Varliklar
Hesaplar 1───* Islemler    *───1 Varliklar
```

- Üç emir türü tek `Emirler` tablosunda tutulur (`EmirTuru` sütunu: Piyasa / Limit / Stop).
- Bir hesapta bir varlık için tek pozisyon olabilir.
- Para ve fiyat alanları `decimal` (18,4).

## Kurulum ve çalıştırma

Gereksinimler: Visual Studio ve .NET 10 SDK.

```bash
git clone https://github.com/Hasankr-27/portfolio_sim.git
cd portfolio_sim
dotnet build
dotnet test
dotnet run --project src/PortfolioSim.ConsoleDemo
```

Demo, 100.000 TRY'lik bir hesap açar, THYAO piyasa alışı ve AAPL için limit alış emri verir.
Simüle fiyat limite inince emir gerçekleşir; USD tutar TRY'ye çevrilir ve portföy değeri gösterilir.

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
