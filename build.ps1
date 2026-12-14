# 构建脚本：生成图标 -> 用系统自带 csc 编译 -> 输出单文件 exe
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "找不到 csc.exe：$csc" }

& (Join-Path $PSScriptRoot 'scripts\make-icon.ps1')

$distDir = Join-Path $root 'dist'
if (-not (Test-Path $distDir)) { New-Item -ItemType Directory -Path $distDir -Force | Out-Null }
$exe = Join-Path $distDir 'DeskVeil.exe'

& $csc /nologo /target:winexe /platform:anycpu /optimize+ /warnaserror- `
    "/out:$exe" `
    "/win32icon:$(Join-Path $root 'assets\icon.ico')" `
    /reference:System.dll `
    /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll `
    (Join-Path $root 'src\Program.cs')

if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }

Get-Item $exe | Select-Object FullName, @{n = '大小KB'; e = { [math]::Round($_.Length / 1KB, 1) } } | Format-List

