# PortfolioSim — Portföy ve Emir Simülatörü

Nesne Tabanlı Programlama dersi dönem projesi (bireysel).

PortfolioSim, **gerçek para kullanmayan** bir borsa simülatörüdür. Kullanıcı sanal bir hesapla
piyasa, limit ve stop emirleri verir; fiyat emrin koşuluna ulaşınca emir otomatik gerçekleşir,
bakiye ve portföy güncellenir.

> ⚠️ Bu uygulama bir **simülasyondur**. Gerçek alım-satım yapmaz ve **yatırım tavsiyesi değildir**.

## Özellikler

- Üç emir türü: **piyasa** (hemen), **limit** (alışta fiyat limite inince, satışta limite çıkınca), **stop** (satışta fiyat stopun altına düşünce, alışta stopun üstüne çıkınca).
- Hesap bakiyesi ve pozisyon (adet, ortalama maliyet) takibi; yetersiz bakiye veya adette emir iptal edilir.
- Fiyat kaynağı değiştirilebilir: şimdilik rastgele yürüyüşle üretilen **simüle fiyat** (seed ile tekrarlanabilir).
- SQLite veritabanında hesap, varlık, pozisyon, emir ve işlem kayıtları.
- xUnit ile otomatik testler ve konsol demosu.

### Yol haritası
- [ ] Gerçek fiyat kaynağı (döviz, altın, hisse için ücretsiz API)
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
| `PortfolioSim.Business` | İş mantığı: fiyat sağlayıcılar, `EmirMotoru`. |
| `PortfolioSim.Tests` | xUnit testleri (emir koşulları, bakiye, veritabanı eşlemesi). |
| `PortfolioSim.ConsoleDemo` | Konsolda kısa demo akışı. |

## Kullanılan OOP kavramları

| Kavram | Nerede |
|---|---|
| Soyut sınıf | `Emir` |
| Kalıtım ve çok biçimlilik | `PiyasaEmri`, `LimitEmri`, `StopEmri`; her biri `KosulSaglandiMi` metodunu kendi kuralıyla yazar |
| Arayüz (interface) | `IFiyatSaglayici` ve `SimuleFiyatSaglayici`; `IVeriDeposu<T>` |
| Generic yapılar | `IVeriDeposu<T>`, `VeriDeposu<T>`, `List<T>`, `Dictionary<K,V>` |
| Kapsülleme | `private set` property'ler; `Hesap.Bakiye` yalnızca `ParaYatir`/`ParaCek` ile değişir; pozisyon listesi `IReadOnlyList` olarak açılır |
| Özel exception | `YetersizBakiyeException`, `GecersizEmirException` |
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

Demo, 185 TL'ye 10 adet limit alış emri verir ve simüle fiyat bu seviyeye inince emrin
gerçekleştiğini gösterir.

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
