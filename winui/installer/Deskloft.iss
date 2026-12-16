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
SetupIconFile=..\Assets\DeskloftIcon.ico
UninstallDisplayIcon={app}\Assets\DeskloftIcon.ico
; The wizard's pictures: Deskloft's D (winui/Assets/icone.py makes them), not Inno Setup's own.
WizardSmallImageFile=WizardSmall.bmp,WizardSmall2x.bmp
WizardImageFile=WizardLarge.bmp,WizardLarge2x.bmp
UninstallDisplayName=Deskloft
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; The app (and its engines) closed before its files are replaced, and opened again after.
CloseApplications=yes
RestartApplications=no
LicenseFile=..\..\LICENSE-MIT
; The files of Documenti, Tabelle and Presentazioni known to Explorer (see [Registry]).
ChangesAssociations=yes

[Languages]
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; Only the suite's apps in Start (no link named Deskloft), not in a folder, each with its own
; icon with its letter and opening on it (Launch.cs reads the switch).
Name: "{autoprograms}\Email"; Filename: "{app}\Email.exe"; Parameters: "--posta"; IconFilename: "{app}\Assets\AppIcon.ico"
Name: "{autoprograms}\Calendario"; Filename: "{app}\Email.exe"; Parameters: "--calendario"; IconFilename: "{app}\Assets\CalendarIcon.ico"
Name: "{autoprograms}\Persone"; Filename: "{app}\Email.exe"; Parameters: "--persone"; IconFilename: "{app}\Assets\PeopleIcon.ico"
Name: "{autoprograms}\Note"; Filename: "{app}\Email.exe"; Parameters: "--attivita"; IconFilename: "{app}\Assets\TasksIcon.ico"
Name: "{autoprograms}\Drive"; Filename: "{app}\Email.exe"; Parameters: "--drive"; IconFilename: "{app}\Assets\DriveRail.ico"
Name: "{autoprograms}\Documenti"; Filename: "{app}\Email.exe"; Parameters: "--documenti"; IconFilename: "{app}\Assets\DocumentsIcon.ico"
Name: "{autoprograms}\Tabelle"; Filename: "{app}\Email.exe"; Parameters: "--tabelle"; IconFilename: "{app}\Assets\SheetsIcon.ico"
Name: "{autoprograms}\Presentazioni"; Filename: "{app}\Email.exe"; Parameters: "--presentazioni"; IconFilename: "{app}\Assets\SlidesIcon.ico"

[Registry]
; Documenti, Tabelle and Presentazioni offered in "Apri con" for their files, each file with its
; own icon once one of them is chosen to open it; nothing taken from the app that opens them now.
Root: HKA; Subkey: "Software\Classes\Deskloft.Documento"; ValueType: string; ValueName: ""; ValueData: "Documento"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Deskloft.Documento\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\Assets\DocumentsFile.ico"
Root: HKA; Subkey: "Software\Classes\Deskloft.Documento\Application"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Documenti"
Root: HKA; Subkey: "Software\Classes\Deskloft.Documento\Application"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: "{app}\Assets\DocumentsIcon.ico"
Root: HKA; Subkey: "Software\Classes\Deskloft.Documento\shell\open"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "Documenti"
Root: HKA; Subkey: "Software\Classes\Deskloft.Documento\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Email.exe"" --documenti ""%1"""
Root: HKA; Subkey: "Software\Classes\.docx\OpenWithProgids"; ValueType: string; ValueName: "Deskloft.Documento"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.doc\OpenWithProgids"; ValueType: string; ValueName: "Deskloft.Documento"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.odt\OpenWithProgids"; ValueType: string; ValueName: "Deskloft.Documento"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.rtf\OpenWithProgids"; ValueType: string; ValueName: "Deskloft.Documento"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Deskloft.Tabella"; ValueType: string; ValueName: ""; ValueData: "Foglio di calcolo"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Deskloft.Tabella\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\Assets\SheetsFile.ico"
Root: HKA; Subkey: "Software\Classes\Deskloft.Tabella\Application"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Tabelle"
Root: HKA; Subkey: "Software\Classes\Deskloft.Tabella\Application"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: "{app}\Assets\SheetsIcon.ico"
Root: HKA; Subkey: "Software\Classes\Deskloft.Tabella\shell\open"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "Tabelle"
Root: HKA; Subkey: "Software\Classes\Deskloft.Tabella\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Email.exe"" --tabelle ""%1"""
Root: HKA; Subkey: "Software\Classes\.xlsx\OpenWithProgids"; ValueType: string; ValueName: "Deskloft.Tabella"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.xls\OpenWithProgids"; ValueType: string; ValueName: "Deskloft.Tabella"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.ods\OpenWithProgids"; ValueType: string; ValueName: "Deskloft.Tabella"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.csv\OpenWithProgids"; ValueType: string; ValueName: "Deskloft.Tabella"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Deskloft.Presentazione"; ValueType: string; ValueName: ""; ValueData: "Presentazione"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Deskloft.Presentazione\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\Assets\SlidesFile.ico"
Root: HKA; Subkey: "Software\Classes\Deskloft.Presentazione\Application"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Presentazioni"
Root: HKA; Subkey: "Software\Classes\Deskloft.Presentazione\Application"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: "{app}\Assets\SlidesIcon.ico"
Root: HKA; Subkey: "Software\Classes\Deskloft.Presentazione\shell\open"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "Presentazioni"
Root: HKA; Subkey: "Software\Classes\Deskloft.Presentazione\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Email.exe"" --presentazioni ""%1"""
Root: HKA; Subkey: "Software\Classes\.pptx\OpenWithProgids"; ValueType: string; ValueName: "Deskloft.Presentazione"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.ppt\OpenWithProgids"; ValueType: string; ValueName: "Deskloft.Presentazione"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.odp\OpenWithProgids"; ValueType: string; ValueName: "Deskloft.Presentazione"; ValueData: ""; Flags: uninsdeletevalue

[Run]
Filename: "{app}\Email.exe"; Description: "{cm:LaunchProgram,Deskloft}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; The tray icon keeps the app running when its window is closed: stopped before its files go.
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM Email.exe /T"; Flags: runhidden; RunOnceId: "StopDeskloft"
