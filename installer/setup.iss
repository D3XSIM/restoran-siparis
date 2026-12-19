; Restoran Sipariş kurulumu (Inno Setup 6.3 veya üstü).
; Önce programı yayınlayın (README, "Geliştirme" bölümü), sonra:
;   ISCC.exe /DAppVersion=1.3.0 installer\setup.iss
; Çıktı: artifacts\RestoranSiparis-Kurulum-1.3.0.exe

#ifndef AppVersion
  #define AppVersion "1.3.0"
#endif
#define AppName "Restoran Sipariş"
#define AppExe "RestoranSiparis.exe"
#define RuleName "Restoran Siparis"

[Setup]
; AppId sürümler arasında değişmemeli; güncelleme eski kurulumu bununla bulur.
AppId={{6E0B7C52-6B0B-4B7E-9C0E-3B5A1D7F2A41}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppName}
DefaultDirName={autopf}\RestoranSiparis
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts
OutputBaseFilename=RestoranSiparis-Kurulum-{#AppVersion}
SetupIconFile=..\src\RestoranSiparis.Desktop\uygulama.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "masaustu"; Description: "Masaüstüne kısayol ekle"
Name: "acilista"; Description: "Windows açılınca programı başlat"; Flags: unchecked

[InstallDelete]
; Eski sürümün arayüz dosyaları birikmesin.
Type: filesandordirs; Name: "{app}\wwwroot"

[Dirs]
; İşletme verisi. Kasayı farklı Windows kullanıcıları açabildiği için hepsi yazabilmeli.
; Program kaldırılınca bu klasör bilerek silinmez.
Name: "{commonappdata}\RestoranSiparis"; Permissions: users-modify; Flags: uninsneveruninstall

[Files]
Source: "..\artifacts\program\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: masaustu
Name: "{commonstartup}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: acilista

[Run]
; Telefonların bağlanabilmesi için yalnızca bu programa, yalnızca özel ve etki alanı ağlarında, yalnızca aynı ağdan izin verilir.
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#RuleName}"""; Flags: runhidden
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""{#RuleName}"" dir=in action=allow program=""{app}\{#AppExe}"" protocol=TCP profile=private,domain remoteip=localsubnet"; Flags: runhidden; StatusMsg: "Güvenlik duvarı ayarlanıyor..."
Filename: "{app}\{#AppExe}"; Description: "{#AppName} programını aç"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#RuleName}"""; Flags: runhidden; RunOnceId: "GuvenlikDuvari"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and not UninstallSilent then
    MsgBox('Program kaldırıldı. İşletme verileriniz ve yedekleriniz silinmedi:' + #13#10 +
      ExpandConstant('{commonappdata}\RestoranSiparis'), mbInformation, MB_OK);
end;
