#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\AuraBarWin-win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

[Setup]
AppId={{8D4F62C3-9E41-4F91-B10E-A9B7E5C42100}
AppName=AuraBarWin
AppVersion={#AppVersion}
AppPublisher=byteStackForge
AppPublisherURL=https://github.com/byteStackForge/AuraBarWin
DefaultDirName={localappdata}\Programs\AuraBarWin
DefaultGroupName=AuraBarWin
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=AuraBarWin-{#AppVersion}-Setup-win-x64
SetupIconFile=..\src\AuraBarWin.App\Assets\AuraBarWin.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LanguageDetectionMethod=uilanguage
ShowLanguageDialog=no
CloseApplications=force
RestartApplications=yes

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "installed.marker"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\AuraBarWin"; Filename: "{app}\AuraBarWin.exe"
Name: "{autodesktop}\AuraBarWin"; Filename: "{app}\AuraBarWin.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\AuraBarWin.exe"; Description: "{cm:LaunchProgram,AuraBarWin}"; Flags: nowait postinstall skipifsilent
