; Smart-Zapret-Host Windows Desktop Installer (Inno Setup 6)
#ifndef AppVersion
  #define AppVersion "3.1.0"
#endif
#ifndef SourceDir
  #define SourceDir ".."
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

[Setup]
AppId={{B5BFC721-42DD-4B80-B57A-4AB9D78E3E74}
AppName=Smart-Zapret-Host
AppVersion={#AppVersion}
AppVerName=Smart-Zapret-Host v{#AppVersion}
AppPublisher=Baseus-lab
AppPublisherURL=https://github.com/Baseus-lab/Smart-Zapret-Host
AppSupportURL=https://github.com/Baseus-lab/Smart-Zapret-Host/issues
DefaultDirName={autopf}\Smart-Zapret-Host
DefaultGroupName=Smart-Zapret-Host
AllowNoIcons=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=Smart-Zapret-Host-v{#AppVersion}-Setup
SetupIconFile={#SourceDir}\src\app.ico
UninstallDisplayIcon={app}\Smart-Zapret-Host.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "Запускать Smart-Zapret-Host вместе с Windows (в трее)"; GroupDescription: "Дополнительно:"; Flags: unchecked

[Files]
Source: "{#SourceDir}\shared\*"; DestDir: "{app}\shared"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#SourceDir}\lists\*-user.txt"; DestDir: "{app}\lists"; Flags: onlyifdoesntexist uninsneveruninstall skipifsourcedoesntexist
Source: "{#SourceDir}\Smart-Zapret-Host.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\bin\*"; DestDir: "{app}\bin"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#SourceDir}\lua\*"; DestDir: "{app}\lua"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#SourceDir}\lists\*"; Excludes: "*-user.txt"; DestDir: "{app}\lists"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#SourceDir}\profiles\*"; DestDir: "{app}\profiles"; Flags: onlyifdoesntexist uninsneveruninstall recursesubdirs createallsubdirs
Source: "{#SourceDir}\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\CHANGELOG.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Dirs]
Name: "{app}\data"; Permissions: users-modify

[Icons]
Name: "{group}\Smart-Zapret-Host"; Filename: "{app}\Smart-Zapret-Host.exe"
Name: "{group}\Удалить Smart-Zapret-Host"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Smart-Zapret-Host"; Filename: "{app}\Smart-Zapret-Host.exe"; Tasks: desktopicon

[Run]
Filename: "schtasks.exe"; Parameters: "/create /tn SmartZapretHost /tr ""\""{app}\Smart-Zapret-Host.exe\"" -tray"" /sc onlogon /delay 0000:05 /rl highest /f"; Flags: runhidden; Tasks: autostart
Filename: "{app}\Smart-Zapret-Host.exe"; Description: "Запустить Smart-Zapret-Host"; Flags: nowait postinstall skipifsilent runascurrentuser

[UninstallRun]
Filename: "schtasks.exe"; Parameters: "/delete /tn SmartZapretHost /f"; Flags: runhidden; RunOnceId: "DelAutostart"
