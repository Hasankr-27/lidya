# PortfolioSim — CLAUDE.md

Nesne Tabanlı Programlama (2. sınıf) bireysel dönem projesi. Portföy ve emir **simülatörü**
(C#, .NET 10, EF Core + SQLite, katmanlı mimari). Uygulama **gerçek alım-satım yapmaz**, tamamen simülasyondur.

## Dönem projesi yönergesinden zorunlu kurallar
- Visual Studio + C#, masaüstü (Windows Forms) uygulaması.
- Arayüzde **DevExpress** bileşenleri (GridControl vb.) kullanılacak; standart WinForms tek başına yetmez.
- Veritabanı zorunlu, **Access hariç** (bizde SQLite + EF Core). Birden fazla ilişkili tablo, CRUD, girdi doğrulama, anlamlı hata mesajları.
- **GitHub** zorunlu: süreç içinde oluşmuş, düzenli ve anlamlı commit geçmişi + açıklayıcı README.
- **API anahtarı, parola, connection string repoya girmez** (`.env`, `appsettings.Development.json` `.gitignore`'da).
- **Yapay zeka özelliği zorunlu** (+10). Yapay zeka araçları kullanıldıysa (kod yardımı veya özellik) **raporda belirtilir**.
- OOP: sınıf/nesne, kapsülleme, kalıtım/çok biçimlilik, interface/soyut sınıf, koleksiyon ve generic, try/catch, katmanlı mimari.
- Teslim: GitHub reposu + yazılı rapor + sunum/canlı demo.
- Rubrik: işlevsellik 25, OOP ve kod kalitesi 20, veritabanı 15, DevExpress arayüz 10, GitHub 10, rapor 10, sunum 10 (+10 yapay zeka).

## Kapsam ve dış kaynaklar
- **Arayüz kapsamda:** `PortfolioSim.UI` DevExpress WinForms 26.1 (deneme lisansı) ile yapıldı. Paketler nuget.org'dan gelir; derlemek için DevExpress lisans anahtarı gerekir.
- Döviz: **TCMB** günlük kuru (`TcmbKurServisi`, `today.xml`) bağlı; `DovizFiyatSaglayici`, `YedekliKurServisi` (TCMB yoksa simülasyon). Frankfurter (`FrankfurterKurServisi`) alternatif olarak duruyor. Günde bir istek, sonrası önbellek (bellek + `Kurlar` tablosu).
- ABD hisseleri: `FINNHUB_API_KEY` varsa Finnhub, yoksa simülasyon. BIST gerçek fiyatları kapsam dışı; simülasyonda kalır.
- Yapay zeka: Asistan sekmesi, `GEMINI_API_KEY` varsa Google Gemini, yoksa çevrimdışı yedek.
- Testler gerçek API'ye istek atmaz; HTTP için `SahteHttpIsleyici` kullanılır.

## Katmanlar
- `PortfolioSim.Domain` — sınıflar, enum'lar, özel exception'lar (başka katmana bağımlı değil)
- `PortfolioSim.Data` — EF Core + SQLite, DbContext, depolar, migration'lar (Domain'e bağlı)
- `PortfolioSim.Business` — fiyat sağlayıcılar, kur servisi, emir motoru, portföy hesaplayıcı (Domain, Data'ya bağlı)
- `PortfolioSim.Tests` — xUnit testleri
- `PortfolioSim.ConsoleDemo` — konsol demosu (Business'a bağlı)
- `PortfolioSim.UI` — DevExpress WinForms arayüzü (Business'a bağlı; iş mantığı içermez)

## Varlık kapsamı
Kripto **yok**.
- ABD hisseleri (USD): AAPL, MSFT, NVDA, TSLA, AMZN
- BIST hisseleri (TRY): THYAO, GARAN, ASELS, EREGL, BIMAS
- Döviz çiftleri, TL karşısında (TRY): USDTRY, EURTRY, GBPTRY, CHFTRY, JPYTRY

## Hesap para birimi kuralı
- Her hesabın tek para birimi var, varsayılan **TRY**.
- Varlık fiyatı kendi para biriminde gelir; emir maliyeti ve portföy değeri `IKurServisi` ile **hesap para birimine** çevrilir.
- Pozisyonun ortalama maliyeti hesap para biriminde tutulur (kur farkı kâr/zarara yansır).

## Kodlama kuralları
- Para, fiyat ve kur için her yerde `decimal`.
- İş mantığı arayüze yazılmaz; arayüz yalnızca Business katmanını çağırır.
- Soyut sınıf, interface, kapsülleme (private set), generic ve özel exception kullanılır.
- Kod sade, yorumlar öğrencinin sunumda anlatabileceği kadar açıklayıcı.
- Sınıf ve metod adları Türkçe.
- Küçük ve anlamlı commit'ler; gizli anahtarlar repoya girmez.
- Her değişiklikten sonra `dotnet build` ve `dotnet test`.

## Ürün kuralları
- Arayüzde "**yatırım tavsiyesi değildir**" notu bulunur.
- Yapay zeka **alım-satım tavsiyesi vermez**; yalnızca özetler ve açıklar.
