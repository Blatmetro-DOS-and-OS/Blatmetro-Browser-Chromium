#define MyAppName "Blatmetro Browser"
#define MyAppVersion "0.4.8"
#define MyAppPublisher "Blatmetro"

[Setup]
AppId={{A7C79E71-4F53-4A92-8F1B-6C85E38D29A4}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\Blatmetro Browser
DefaultGroupName=Blatmetro Browser
OutputDir=installer-output
OutputBaseFilename=BlatmetroBrowser-Setup-{#MyAppVersion}-x64
SetupIconFile=Assets\BlatmetroBrowser.ico
AppMutex=Local\BlatmetroBrowser.SingleInstance
ChangesAssociations=yes
UsePreviousAppDir=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
WizardStyle=modern
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
UninstallDisplayIcon={app}\BlatmetroBrowser.exe

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Дополнительно:"; Flags: unchecked

[Files]
Source: "publish\win-x64\*"; DestDir: "{app}"; Excludes: "*.pdb,*.log"; Flags: ignoreversion recursesubdirs createallsubdirs

[Registry]
Root: HKCU; Subkey: "Software\Classes\BlatmetroBrowser.URL"; ValueType: string; ValueData: "Blatmetro Browser"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\BlatmetroBrowser.URL"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\BlatmetroBrowser.URL\DefaultIcon"; ValueType: string; ValueData: """{app}\BlatmetroBrowser.exe"",0"
Root: HKCU; Subkey: "Software\Classes\BlatmetroBrowser.URL\shell\open\command"; ValueType: string; ValueData: """{app}\BlatmetroBrowser.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Blatmetro\Browser\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Blatmetro Browser"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Blatmetro\Browser\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Просмотр веб-страниц в Blatmetro Browser"
Root: HKCU; Subkey: "Software\Blatmetro\Browser\Capabilities"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: """{app}\BlatmetroBrowser.exe"",0"
Root: HKCU; Subkey: "Software\Blatmetro\Browser\Capabilities\URLAssociations"; ValueType: string; ValueName: "http"; ValueData: "BlatmetroBrowser.URL"
Root: HKCU; Subkey: "Software\Blatmetro\Browser\Capabilities\URLAssociations"; ValueType: string; ValueName: "https"; ValueData: "BlatmetroBrowser.URL"
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "Blatmetro Browser"; ValueData: "Software\Blatmetro\Browser\Capabilities"; Flags: uninsdeletevalue

[Icons]
Name: "{autoprograms}\Blatmetro Browser"; Filename: "{app}\BlatmetroBrowser.exe"
Name: "{autodesktop}\Blatmetro Browser"; Filename: "{app}\BlatmetroBrowser.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\BlatmetroBrowser.exe"; Description: "Запустить Blatmetro Browser"; Flags: postinstall nowait skipifsilent
