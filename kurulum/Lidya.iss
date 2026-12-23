; Lidya — kurulum betiği (Inno Setup 6)
;
; Önce uygulamayı .NET kurulu olmayan bilgisayarlarda da çalışacak biçimde (self-contained) yayımla:
;   dotnet publish Lidya.UI -c Release -r win-x64 --self-contained true -p:Version=1.0.0 -o kurulum/yayin
; Sonra bu betiği derle:
;   ISCC.exe kurulum\Lidya.iss      →  kurulum\cikti\Lidya-Setup.exe
;
; Kurulum yeri kullanıcının kendi klasörüdür ({localappdata}\Programs\Lidya), yönetici izni istenmez.
; Uygulama veritabanını (portfoysim.db) ve günlüğü (portfoysim.log) exe'nin yanına yazdığı için
; yazma izni olmayan Program Files kullanılmaz.
;
; Pakete veritabanı, günlük ve yedek KONMAZ: yeni kurulum boş veritabanıyla başlar.
; API anahtarları pakette yoktur; uygulama onları ortam değişkenlerinden okur (GEMINI_API_KEY, FINNHUB_API_KEY).

#define UygulamaAdi     "Lidya"
#define UygulamaSurumu  "1.0.0"
#define Yayinci         "Hasan Kara"
#define ExeAdi          "Lidya.UI.exe"
#define YayinKlasoru    "yayin"

[Setup]
; AppId kurulumu tanımlar; güncellemelerde aynı kalmalı (kaldırıcı ve "üzerine kur" buna bakar).
AppId={{8E3B6C2A-4F1D-4C7E-9A5B-2D6F0E7A1C34}
AppName={#UygulamaAdi}
AppVersion={#UygulamaSurumu}
AppVerName={#UygulamaAdi} {#UygulamaSurumu}
AppPublisher={#Yayinci}
AppCopyright=© 2026 {#Yayinci}
VersionInfoVersion={#UygulamaSurumu}
VersionInfoCompany={#Yayinci}
VersionInfoDescription={#UygulamaAdi} Kurulumu

DefaultDirName={localappdata}\Programs\{#UygulamaAdi}
DefaultGroupName={#UygulamaAdi}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest

; Yayın win-x64; 64 bit Windows'ta 64 bit modda kurulur.
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

SetupIconFile=..\Lidya.UI\lidya.ico
UninstallDisplayIcon={app}\{#ExeAdi}
UninstallDisplayName={#UygulamaAdi}

OutputDir=cikti
OutputBaseFilename=Lidya-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

; Uygulama açıksa kurulum/kaldırma onu kapatmayı önerir (dosyalar kilitli kalmasın).
CloseApplications=yes

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "masaustu"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; Yayın klasörünün tamamı. Excludes bir güvenlik ağıdır: yayın klasörüne yanlışlıkla bir veritabanı, günlük ya da
; yedek düşse bile pakete girmez. Hata ayıklama dosyaları (.pdb) son kullanıcıya gerekmez.
Source: "{#YayinKlasoru}\*"; DestDir: "{app}"; \
    Excludes: "*.pdb,*.db,*.db-shm,*.db-wal,*.db.*,*.log,*.log.*,*yedek*,*bozuk*,arayuz-tercihleri.json,.env,appsettings.Development.json"; \
    Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\Lidya.UI\lidya.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#UygulamaAdi}"; Filename: "{app}\{#ExeAdi}"; IconFilename: "{app}\lidya.ico"
Name: "{autoprograms}\{#UygulamaAdi} kaldır"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#UygulamaAdi}"; Filename: "{app}\{#ExeAdi}"; IconFilename: "{app}\lidya.ico"; Tasks: masaustu

[Run]
Filename: "{app}\{#ExeAdi}"; Description: "{cm:LaunchProgram,{#UygulamaAdi}}"; Flags: nowait postinstall skipifsilent
