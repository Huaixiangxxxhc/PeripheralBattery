; 外设电量 - Inno Setup 6 安装器脚本
;
; 构建（在仓库根目录执行 installer\build.ps1 即可自动完成以下两步）：
;   dotnet publish PeripheralBattery.csproj -c Release -r win-x64 --self-contained true ^
;     -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true ^
;     -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist\app
;   ISCC.exe installer\PeripheralBattery.iss
; 输出：dist\PeripheralBattery-Setup-1.0.0.exe
; 默认安装目录：第一个可用的非系统本地固定盘下的 PeripheralBattery 文件夹（通常为 D:\PeripheralBattery）；
; 没有可用的非系统固定盘时，回退到当前用户的 %LOCALAPPDATA%\Programs\PeripheralBattery。
; 界面语言：简体中文 / English；交互安装时显示语言选择对话框，静默安装可用 /LANG=zh 或 /LANG=en 指定。

#define MyAppName "外设电量"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Huaixiangxxxhc"
#define MyAppURL "https://github.com/Huaixiangxxxhc/PeripheralBattery"
#define MyAppExeName "PeripheralBattery.exe"
#define MyAppDirName "PeripheralBattery"

[Setup]
AppId={{B9F4B4D2-7E4A-4E1A-9E6C-2B7A5C3D8F01}
AppName={cm:AppName}
AppVersion={#MyAppVersion}
AppVerName={cm:AppVerName,{#MyAppVersion}}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}/releases
VersionInfoVersion={#MyAppVersion}.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} 安装程序
VersionInfoProductName={#MyAppName}
DefaultDirName={code:GetDefaultDir}
DefaultGroupName={cm:AppName}
DisableProgramGroupPage=yes
DisableReadyPage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=PeripheralBattery-Setup-{#MyAppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=yes
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={cm:AppName}
SetupLogging=yes

[Languages]
Name: "zh"; MessagesFile: "ChineseSimplified.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
zh.AppName=外设电量
zh.AppVerName=外设电量 %1
zh.TasksGroup=附加任务：
zh.TaskAutostart=开机自动启动（随当前 Windows 用户登录）
zh.TaskDesktopIcon=创建桌面快捷方式
zh.RunAfterInstall=立即启动 外设电量
en.AppName=Peripheral Battery
en.AppVerName=Peripheral Battery %1
en.TasksGroup=Additional tasks:
en.TaskAutostart=Start automatically when I sign in
en.TaskDesktopIcon=Create a desktop shortcut
en.RunAfterInstall=Launch Peripheral Battery

[Tasks]
Name: "autostart"; Description: "{cm:TaskAutostart}"; GroupDescription: "{cm:TasksGroup}"; Flags: checkedonce
Name: "desktopicon"; Description: "{cm:TaskDesktopIcon}"; GroupDescription: "{cm:TasksGroup}"; Flags: unchecked

[Files]
Source: "..\dist\app\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{cm:AppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{cm:AppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "PeripheralBattery"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:RunAfterInstall}"; Flags: nowait postinstall skipifsilent

[Code]
const
  DRIVE_FIXED = 3;

function GetDriveTypeW(RootPath: String): Cardinal;
  external 'GetDriveTypeW@kernel32.dll stdcall';

// 供 DefaultDirName={code:GetDefaultDir} 调用：按盘符顺序选择第一个非系统固定盘。
function GetDefaultDir(Param: String): String;
var
  Drive: Integer;
  RootPath, SystemDrive: String;
begin
  SystemDrive := Uppercase(Copy(ExpandConstant('{sd}'), 1, 2));
  for Drive := Ord('C') to Ord('Z') do
  begin
    if Uppercase(Chr(Drive) + ':') = SystemDrive then
      Continue;
    RootPath := Chr(Drive) + ':\';
    if GetDriveTypeW(RootPath) = DRIVE_FIXED then
    begin
      Result := RootPath + '{#MyAppDirName}';
      Exit;
    end;
  end;
  // 只有系统盘（或没有其他本地固定盘）时，回退到当前用户目录。
  Result := ExpandConstant('{localappdata}') + '\Programs\{#MyAppDirName}';
end;

procedure KillRunningApp;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM {#MyAppExeName} /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    KillRunningApp;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  RunKey, AppPath, Value: String;
  ResultCode: Integer;
begin
  RunKey := 'Software\Microsoft\Windows\CurrentVersion\Run';
  if CurUninstallStep = usUninstall then
  begin
    KillRunningApp;
    AppPath := Lowercase(ExpandConstant('{app}\'));
    if RegQueryStringValue(HKCU, RunKey, 'PeripheralBattery', Value) then
      if Pos(AppPath, Lowercase(Value)) > 0 then
        RegDeleteValue(HKCU, RunKey, 'PeripheralBattery');
  end;
end;
