# DeskVeil Launcher · 便携版打包脚本
# 需要：Node（已装 electron 依赖）、.NET Framework 自带的 csc.exe
# 产物：release\DeskVeil-<version>-win-x64\ 以及同名 zip
param(
  [string]$ElectronDist = ''
)

$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($root)) { throw "无法确定脚本所在目录" }
$root = [System.IO.Path]::GetFullPath($root).TrimEnd('\')
if ($root -match '^[A-Za-z]:$' -or $root.Length -lt 8) { throw "脚本目录异常：$root" }

if ([string]::IsNullOrWhiteSpace($ElectronDist)) {
  $ElectronDist = Join-Path $root 'app\node_modules\electron\dist'
}
$ElectronDist = [System.IO.Path]::GetFullPath($ElectronDist)
if (-not (Test-Path -LiteralPath (Join-Path $ElectronDist 'electron.exe'))) {
  throw "找不到 Electron 运行时：$ElectronDist（请先在 app 目录执行 npm install）"
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "找不到 csc.exe：$csc" }

$pkgFile = Join-Path $root 'app\package.json'
if (-not (Test-Path -LiteralPath $pkgFile)) { throw "找不到 $pkgFile" }
$version = (Get-Content -LiteralPath $pkgFile -Raw | ConvertFrom-Json).version
if ([string]::IsNullOrWhiteSpace($version)) { throw "package.json 缺少 version" }

$releaseRoot = Join-Path $root 'release'
if (-not (Test-Path -LiteralPath $releaseRoot)) { New-Item -ItemType Directory -Path $releaseRoot -Force | Out-Null }
$out = Join-Path $releaseRoot "DeskVeil-$version-win-x64"
$out = [System.IO.Path]::GetFullPath($out)
# 只允许删除 release 目录下、名字以 DeskVeil- 开头的子目录
if (-not $out.StartsWith($releaseRoot + '\', [System.StringComparison]::OrdinalIgnoreCase) -or
    ([System.IO.Path]::GetFileName($out) -notlike 'DeskVeil-*') -or
    $out.TrimEnd('\') -eq $releaseRoot.TrimEnd('\')) {
  throw "输出路径不在预期范围：$out"
}

Write-Host "==> 编译 C# 内核"
& $csc /nologo /target:exe /codepage:65001 /platform:anycpu /optimize+ /out:"$root\app\core\DeskVeilCore.exe" /r:System.dll /r:System.Drawing.dll /r:System.Runtime.Serialization.dll "$root\core-src\DeskVeilCore.cs"
if ($LASTEXITCODE -ne 0) { throw "内核编译失败" }

Write-Host "==> 复制 Electron 运行时"
if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
New-Item -ItemType Directory -Path $out -Force | Out-Null
Copy-Item -Path (Join-Path $ElectronDist '*') -Destination $out -Recurse -Force
Remove-Item -LiteralPath (Join-Path $out 'resources\default_app.asar') -Force -ErrorAction SilentlyContinue
Rename-Item -LiteralPath (Join-Path $out 'electron.exe') -NewName 'DeskVeil.exe'

Write-Host "==> 打包应用资源"
$appOut = Join-Path $out 'resources\app'
New-Item -ItemType Directory -Path $appOut -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'app\package.json') -Destination $appOut -Force
Copy-Item -LiteralPath (Join-Path $root 'app\main.js') -Destination $appOut -Force
Copy-Item -LiteralPath (Join-Path $root 'app\preload.js') -Destination $appOut -Force
Copy-Item -LiteralPath (Join-Path $root 'app\renderer') -Destination $appOut -Recurse -Force
Copy-Item -LiteralPath (Join-Path $root 'app\assets') -Destination $appOut -Recurse -Force
New-Item -ItemType Directory -Path (Join-Path $out 'resources\core') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'app\core\DeskVeilCore.exe') -Destination (Join-Path $out 'resources\core\DeskVeilCore.exe') -Force
if (Test-Path -LiteralPath (Join-Path $root 'README.md')) {
  Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $out -Force
}

Write-Host "==> 压缩"
$zip = "$out.zip"
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -Path (Join-Path $out '*') -DestinationPath $zip -CompressionLevel Optimal

Write-Host "完成：$out"
Write-Host ("压缩包：{0} ({1} MB)" -f $zip, [math]::Round((Get-Item -LiteralPath $zip).Length / 1MB, 1))
