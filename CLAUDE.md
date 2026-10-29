# PortfolioSim — CLAUDE.md

Nesne Tabanlı Programlama (2. sınıf) bireysel dönem projesi. Portföy ve emir **simülatörü**
(C#, .NET, EF Core + SQLite, katmanlı mimari). Sonradan DevExpress'li Windows Forms arayüzü eklenecek.

## Dönem projesi yönergesinden zorunlu kurallar
- Visual Studio + C#, masaüstü (Windows Forms) uygulaması.
- Arayüzde **DevExpress** bileşenleri (GridControl vb.) kullanılacak; standart WinForms tek başına yetmez.
- Veritabanı zorunlu, **Access hariç** herhangi biri. Bizde: SQLite + Entity Framework Core. En az birden fazla ilişkili tablo, CRUD, girdi doğrulama ve anlamlı hata mesajları.
- **GitHub** zorunlu: süreç içinde oluşmuş, düzenli ve anlamlı commit geçmişi (tek seferde yükleme yok) + açıklayıcı README.
- **API anahtarı, parola, connection string repoya girmez** (`.gitignore` ile hariç tutulur: `.env`, `appsettings.Development.json`).
- **Yapay zeka özelliği zorunlu** (+10 puan). Yapay zeka araçları kullanıldıysa (kod yardımı veya uygulama özelliği) **raporda belirtilir**.
- OOP beklentisi: sınıflar/nesneler, kapsülleme, kalıtım/çok biçimlilik, interface/soyut sınıf, koleksiyon ve generic yapılar, try/catch istisna yönetimi, katmanlı mimari.
- Teslim: GitHub reposu + yazılı rapor (kapak, özet, teknolojiler, veritabanı/ER, sınıf yapısı ve OOP kavramları, ekran görüntüleri, zorluklar, sonuç) + sunum/canlı demo.
- Rubrik: işlevsellik 25, OOP ve kod kalitesi 20, veritabanı 15, DevExpress arayüz 10, GitHub 10, rapor 10, sunum 10 (+10 yapay zeka).

## Katmanlar
- `PortfolioSim.Domain` — varlık sınıfları, enum'lar, özel exception'lar (başka katmana bağımlı değil)
- `PortfolioSim.Data` — EF Core + SQLite, DbContext, repository'ler (Domain'e bağlı)
- `PortfolioSim.Business` — iş mantığı: fiyat sağlayıcı, emir motoru (Domain, Data'ya bağlı)
- `PortfolioSim.Tests` — xUnit testleri (Domain, Business'a bağlı)
- `PortfolioSim.ConsoleDemo` — konsol demosu (Business'a bağlı)
- `PortfolioSim.UI` — DevExpress WinForms; **daha sonra eklenecek, şimdilik çözümde yok**

## Kodlama kuralları
- Para ve fiyat için her yerde `decimal`.
- İş mantığı arayüze (UI) yazılmaz; arayüz yalnızca Business katmanını çağırır.
- Soyut sınıf, interface, kapsülleme (private set), generic ve özel exception kullanılır.
- Kod sade olsun, yorumlar öğrencinin sunumda anlatabileceği kadar açıklayıcı olsun.
- Sınıf ve metod adları Türkçe.
- Küçük ve anlamlı commit'ler (adım başına en az bir).
- Her değişiklikten sonra `dotnet build` ve `dotnet test`.

## Ürün kuralları
- Uygulama **gerçek alım-satım yapmaz**, simülasyondur. Arayüzde "yatırım tavsiyesi değildir" notu bulunur.
- Yapay zeka **alım-satım tavsiyesi vermez**; yalnızca özetler ve açıklar.
