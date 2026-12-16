; Deskloft's installer for Windows (Inno Setup 6): the published app folder (out\Email, as
; .github/workflows/winui.yml makes it) installed with its shortcuts and an uninstaller.
;
;   iscc /DAppVersion=0.1.0 /DSourceDir=..\..\out\Email /DOutputDir=..\..\out winui\installer\Deskloft.iss
;
; It installs for the current user, without asking for administrator rights; the first page lets
; whoever has them install it for everyone instead. The app is self-contained (.NET and the
; Windows App SDK come with it), so nothing else is installed.

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\out\Email"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\out"
#endif

[Setup]
; Never change it: Windows knows the installed app, for updates and uninstalling, by this id.
AppId={{39541608-CCED-4F0F-8AD6-EFD8FB721A01}
AppName=Deskloft
AppVersion={#AppVersion}
AppVerName=Deskloft {#AppVersion}
AppPublisher=Daniele Camnasio
AppPublisherURL=https://github.com/danielecamnasio/deskloft-win
AppSupportURL=https://github.com/danielecamnasio/deskloft-win/issues
DefaultDirName={autopf}\Deskloft
DefaultGroupName=Deskloft
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir={#OutputDir}
OutputBaseFilename=Deskloft-Setup-{#AppVersion}-x64
SetupIconFile=..\Assets\AppIcon.ico
UninstallDisplayIcon={app}\Email.exe
UninstallDisplayName=Deskloft
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; The app (and its engines) closed before its files are replaced, and opened again after.
CloseApplications=yes
RestartApplications=no
LicenseFile=..\..\LICENSE-MIT

[Languages]
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Deskloft"; Filename: "{app}\Email.exe"
; Each app of the suite in Start with its own icon, opening on it (Launch.cs reads the switch).
Name: "{autoprograms}\Deskloft\Email"; Filename: "{app}\Email.exe"; Parameters: "--posta"; IconFilename: "{app}\Assets\MailRail.ico"
Name: "{autoprograms}\Deskloft\Calendario"; Filename: "{app}\Email.exe"; Parameters: "--calendario"; IconFilename: "{app}\Assets\CalendarRail.ico"
Name: "{autoprograms}\Deskloft\Persone"; Filename: "{app}\Email.exe"; Parameters: "--persone"; IconFilename: "{app}\Assets\PeopleRail.ico"
Name: "{autoprograms}\Deskloft\Note"; Filename: "{app}\Email.exe"; Parameters: "--attivita"; IconFilename: "{app}\Assets\TasksRail.ico"
Name: "{autoprograms}\Deskloft\Drive"; Filename: "{app}\Email.exe"; Parameters: "--drive"; IconFilename: "{app}\Assets\DriveRail.ico"
Name: "{autoprograms}\Deskloft\Documenti"; Filename: "{app}\Email.exe"; Parameters: "--documenti"; IconFilename: "{app}\Assets\DocumentsRail.ico"
Name: "{autoprograms}\Deskloft\Tabelle"; Filename: "{app}\Email.exe"; Parameters: "--tabelle"; IconFilename: "{app}\Assets\SheetsRail.ico"
Name: "{autoprograms}\Deskloft\Presentazioni"; Filename: "{app}\Email.exe"; Parameters: "--presentazioni"; IconFilename: "{app}\Assets\SlidesRail.ico"
Name: "{autodesktop}\Deskloft"; Filename: "{app}\Email.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Email.exe"; Description: "{cm:LaunchProgram,Deskloft}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; The tray icon keeps the app running when its window is closed: stopped before its files go.
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM Email.exe /T"; Flags: runhidden; RunOnceId: "StopDeskloft"
