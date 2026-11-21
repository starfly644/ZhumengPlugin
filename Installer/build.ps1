# 生成正式安装包：编译 Release → 组装 ZhuMeng.bundle → 打 zip 和 Inno Setup 安装程序
# 用法：powershell -ExecutionPolicy Bypass -File Installer\build.ps1 [-Version 1.0.0]
param(
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'AutoCAD CSharp plug-in.csproj'
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist 'stage'
$bundle = Join-Path $stage 'ZhuMeng.bundle'
$assemblyName = 'AutoCAD CSharp plug-in'

if (-not $Version) {
    $info = Get-Content (Join-Path $root 'Properties\AssemblyInfo.cs') -Raw -Encoding UTF8
    if ($info -notmatch 'AssemblyInformationalVersion\("([^"]+)"\)') { throw '无法从 AssemblyInfo.cs 读取版本号' }
    $Version = $Matches[1]
}
Write-Host "版本：$Version"

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
if (-not $msbuild) { throw '找不到 MSBuild' }

$iscc = @(
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw '找不到 Inno Setup 6（ISCC.exe），请先安装：winget install JRSoftware.InnoSetup' }

$out = Join-Path $root 'bin\Release'
& $msbuild $project -restore -t:Rebuild -p:Configuration=Release -v:m -nologo
if ($LASTEXITCODE -ne 0) { throw '编译失败' }

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
$contents = Join-Path $bundle 'Contents\Windows'
New-Item -ItemType Directory -Force (Join-Path $contents 'x64') | Out-Null
Copy-Item (Join-Path $out "$assemblyName.dll") $contents
Copy-Item (Join-Path $out 'System.Data.SQLite.dll') $contents
Copy-Item (Join-Path $out 'x64\SQLite.Interop.dll') (Join-Path $contents 'x64')

$xml = (Get-Content (Join-Path $PSScriptRoot 'PackageContents.xml') -Raw -Encoding UTF8).Replace('$(Version)', $Version)
[IO.File]::WriteAllText((Join-Path $bundle 'PackageContents.xml'), $xml, (New-Object Text.UTF8Encoding($false)))

$zip = Join-Path $dist "ZhuMengCadTools-$Version-bundle.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $bundle -DestinationPath $zip

& $iscc "/DAppVersion=$Version" "/DStageDir=$stage" "/DOutputDir=$dist" (Join-Path $PSScriptRoot 'setup.iss')
if ($LASTEXITCODE -ne 0) { throw '生成安装程序失败' }

Write-Host ''
Write-Host '完成：'
Get-ChildItem $dist -File | ForEach-Object { Write-Host "  $($_.FullName)" }
