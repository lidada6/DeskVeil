# 生成多尺寸 ICO（2x2 图标网格：三块实心 + 一块半透明，寓意“部分图标被隐藏”）
Add-Type -AssemblyName System.Drawing

$outPath = Join-Path $PSScriptRoot '..\assets\icon.ico'
$outDir = Split-Path $outPath -Parent
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }
$outPath = [System.IO.Path]::GetFullPath($outPath)

$sizes = 16, 24, 32, 48, 64, 128, 256

function New-RoundedRect($x, $y, $w, $h, $r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, $r * 2, $r * 2, 180, 90)
    $p.AddArc($x + $w - $r * 2, $y, $r * 2, $r * 2, 270, 90)
    $p.AddArc($x + $w - $r * 2, $y + $h - $r * 2, $r * 2, $r * 2, 0, 90)
    $p.AddArc($x, $y + $h - $r * 2, $r * 2, $r * 2, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.ScaleTransform(($size / 256.0), ($size / 256.0))

    # 底板
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.Point(0, 0)),
        (New-Object System.Drawing.Point(256, 256)),
        [System.Drawing.Color]::FromArgb(255, 42, 56, 82),
        [System.Drawing.Color]::FromArgb(255, 15, 21, 33))
    $bgPath = New-RoundedRect 0 0 256 256 58
    $g.FillPath($bg, $bgPath)

    # 2x2 图标格
    $tile = 56; $gap = 30
    $startX = (256 - ($tile * 2 + $gap)) / 2
    $startY = $startX
    $white = [System.Drawing.Color]::FromArgb(240, 236, 243, 251)
    $blue = [System.Drawing.Color]::FromArgb(255, 92, 158, 255)
    $faded = [System.Drawing.Color]::FromArgb(70, 92, 158, 255)

    $x1 = $startX
    $x2 = $startX + $tile + $gap
    $y1 = $startY
    $y2 = $startY + $tile + $gap

    $cells = @(
        @([double]$x1, [double]$y1, $white),
        @([double]$x2, [double]$y1, $white),
        @([double]$x1, [double]$y2, $blue),
        @([double]$x2, [double]$y2, $faded)
    )
    foreach ($c in $cells) {
        $path = New-RoundedRect $c[0] $c[1] $tile $tile 14
        $b = New-Object System.Drawing.SolidBrush($c[2])
        $g.FillPath($b, $path)
        $b.Dispose(); $path.Dispose()
    }

    $g.Dispose()
    return $bmp
}

$pngBytes = New-Object System.Collections.ArrayList
foreach ($s in $sizes) {
    $bmp = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    [void]$pngBytes.Add($ms.ToArray())
    $ms.Dispose(); $bmp.Dispose()
}

# 组装 ICO 容器（PNG 负载，Vista+ 支持）
$fs = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $bw.Write([Byte]$dim); $bw.Write([Byte]$dim)
    $bw.Write([Byte]0); $bw.Write([Byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$pngBytes[$i].Length)
    $bw.Write([UInt32]$offset)
    $offset += $pngBytes[$i].Length
}
foreach ($p in $pngBytes) { $bw.Write($p) }
$bw.Flush()
[System.IO.File]::WriteAllBytes($outPath, $fs.ToArray())
$bw.Dispose(); $fs.Dispose()

"图标已生成: $outPath"
