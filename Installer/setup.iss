; 由 build.ps1 调用：ISCC /DAppVersion=x.y.z /DStageDir=... /DOutputDir=... setup.iss

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef StageDir
  #define StageDir "..\dist\stage"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

#define AppName "筑梦装饰 CAD 工具"
#define AppPublisher "筑梦装饰"
#define BundleName "ZhuMeng.bundle"

[Setup]
AppId={{5E0B6F7C-2B8E-4C4B-9D3A-6E7A1C2F9B41}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} 安装程序
DefaultDirName={commonappdata}\Autodesk\ApplicationPlugins\{#BundleName}
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=ZhuMengCadTools-{#AppVersion}-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#AppName}
CloseApplications=yes

[Languages]
Name: "chs"; MessagesFile: "ChineseSimplified.isl"

[InstallDelete]
; 升级时清掉旧版本留下的文件
Type: filesandordirs; Name: "{app}\Contents"

[Files]
Source: "{#StageDir}\{#BundleName}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Messages]
FinishedLabelNoIcons=已在您的电脑中安装了 [name]。%n%n重新启动 AutoCAD 2024 后插件会自动加载，输入 ZMTK 打开图库，ZMTC 打开图层管理器，ZMML 可以修改命令名。

[Code]
function IsAcadRunning(): Boolean;
var
  Locator, Service, Procs: Variant;
begin
  Result := False;
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('.', 'root\CIMV2');
    Procs := Service.ExecQuery('SELECT ProcessId FROM Win32_Process WHERE Name = ''acad.exe''');
    Result := Procs.Count > 0;
  except
  end;
end;

function WaitAcadClosed(): Boolean;
begin
  Result := True;
  while IsAcadRunning() do
  begin
    if MsgBox('检测到 AutoCAD 正在运行，请先保存图纸并关闭 AutoCAD，然后点“重试”。', mbError, MB_RETRYCANCEL) = IDCANCEL then
    begin
      Result := False;
      Exit;
    end;
  end;
end;

function InitializeSetup(): Boolean;
begin
  Result := WaitAcadClosed();
  if Result and not RegKeyExists(HKLM64, 'SOFTWARE\Autodesk\AutoCAD\R24.3') then
    Result := MsgBox('没有检测到 AutoCAD 2024。本插件只支持 AutoCAD 2024，是否仍要继续安装？', mbConfirmation, MB_YESNO) = IDYES;
end;

function InitializeUninstall(): Boolean;
begin
  Result := WaitAcadClosed();
end;
