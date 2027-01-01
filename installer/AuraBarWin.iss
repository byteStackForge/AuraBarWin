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
LanguageDetectionMethod=none
ShowLanguageDialog=no
CloseApplications=force
RestartApplications=yes

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"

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

[Code]
function StopAuraBarWin(const Force: Boolean): Integer;
var
  Parameters: String;
  ResultCode: Integer;
begin
  Parameters := '/IM AuraBarWin.exe /T';
  if Force then
    Parameters := Parameters + ' /F';

  if Exec(ExpandConstant('{sys}\taskkill.exe'), Parameters, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Result := ResultCode
  else
    Result := -1;
end;

function StopAuraBarWinAsAdministrator: Integer;
var
  ResultCode: Integer;
begin
  if ShellExec('runas', ExpandConstant('{sys}\taskkill.exe'), '/IM AuraBarWin.exe /T /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Result := ResultCode
  else
    Result := -1;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  StopResult: Integer;
begin
  Result := '';
  StopResult := StopAuraBarWin(False);
  if StopResult = 128 then
    Exit;

  Sleep(1500);
  StopResult := StopAuraBarWin(True);
  if StopResult = 0 then
    Sleep(500)
  else if StopResult <> 128 then
  begin
    MsgBox('AuraBarWin 可能正在以管理员身份运行。接下来会弹出 Windows 权限请求，用于关闭旧程序并继续安装。', mbInformation, MB_OK);
    StopResult := StopAuraBarWinAsAdministrator();
    if StopResult = 0 then
      Sleep(500)
    else if StopResult <> 128 then
      Result := '需要管理员权限才能关闭正在运行的 AuraBarWin。请允许 Windows 权限请求，或取消安装后右键安装包，选择“以管理员身份运行”。';
  end;
end;
