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

# 解析规则与 Gallery\Update\UpdateModels.cs 的 ChangelogParser 保持一致
$releases = @()
$current = $null
foreach ($raw in Get-Content (Join-Path $root 'CHANGELOG.md') -Encoding UTF8) {
    $line = $raw.Trim()
    if ($line -match '^##\s*v?(?<v>\d+(\.\d+){1,3})\s*(?:[-–—(（]\s*(?<d>[^)）]*?)\s*[)）]?)?\s*$') {
        $current = [ordered]@{ version = $Matches['v']; date = "$($Matches['d'])"; notes = New-Object System.Collections.ArrayList }
        $releases += $current
    }
    elseif ($current -and $line -and -not $line.StartsWith('#') -and -not $line.StartsWith('<!--') -and -not $line.StartsWith('-->')) {
        if ($line -match '^[-*]\s+(.*)$') { $line = $Matches[1].Trim() }
        [void]$current.notes.Add($line)
    }
}
if (-not ($releases | Where-Object { $_.version -eq $Version })) {
    throw "CHANGELOG.md 里没有 $Version 的更新日志，请先在最上面加上“## $Version - 日期”一节"
}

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

# 更新信息：和安装包一起上传到同一目录，插件按 url 相对 latest.json 的位置下载
$setup = Get-Item (Join-Path $dist "ZhuMengCadTools-$Version-Setup.exe")
$manifest = [ordered]@{
    version  = $Version
    url      = $setup.Name
    sha256   = (Get-FileHash $setup.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    size     = $setup.Length
    releases = $releases
}
$json = $manifest | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText((Join-Path $dist 'latest.json'), $json, (New-Object Text.UTF8Encoding($false)))

Write-Host ''
Write-Host '完成：'
Get-ChildItem $dist -File | ForEach-Object { Write-Host "  $($_.FullName)" }
