$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Set-Location 'E:\Project\MHW_Helper'

# 再补一张 mhw-db 的武器 icon 作为对照（彩色小图标）
$mw = Get-Content _cache\mhwdb\weapons.json -Raw | ConvertFrom-Json
$iconUrl = ($mw | Where-Object { $_.assets.icon } | Select-Object -First 1).assets.icon
$bigUrl = ($mw | Where-Object { $_.assets.image } | Select-Object -First 1).assets.image
"icon: $iconUrl"
try {
    Invoke-WebRequest -Uri $iconUrl -OutFile '_cache\icons_probe\mhwdb_wpn_icon.png' -TimeoutSec 25 -Headers @{ 'User-Agent' = 'Mozilla/5.0' }
    $i = [System.Drawing.Image]::FromFile((Resolve-Path '_cache\icons_probe\mhwdb_wpn_icon.png'))
    "  mhw-db icon ok $($i.Width)x$($i.Height)"
    $i.Dispose()
}
catch { "  mhw-db icon fail: $($_.Exception.Message)" }

function Tint([string]$path, [System.Drawing.Color]$color, [int]$size) {
    $src = [System.Drawing.Image]::FromFile((Resolve-Path $path))
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'
    $cm = New-Object System.Drawing.Imaging.ColorMatrix
    $cm.Matrix00 = 0; $cm.Matrix11 = 0; $cm.Matrix22 = 0
    $cm.Matrix40 = $color.R / 255.0
    $cm.Matrix41 = $color.G / 255.0
    $cm.Matrix42 = $color.B / 255.0
    $cm.Matrix33 = 1; $cm.Matrix44 = 1
    $ia = New-Object System.Drawing.Imaging.ImageAttributes
    $ia.SetColorMatrix($cm)
    $rect = New-Object System.Drawing.Rectangle 0, 0, $size, $size
    $g.DrawImage($src, $rect, 0, 0, $src.Width, $src.Height, [System.Drawing.GraphicsUnit]::Pixel, $ia)
    $g.Dispose(); $src.Dispose()
    return $bmp
}

$W = 620; $H = 250
$canvas = New-Object System.Drawing.Bitmap $W, $H
$g = [System.Drawing.Graphics]::FromImage($canvas)
$g.Clear([System.Drawing.Color]::FromArgb(255, 23, 26, 32))
$font = New-Object System.Drawing.Font 'Microsoft YaHei', 11
$small = New-Object System.Drawing.Font 'Consolas', 10
$white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 230, 232, 236))
$dim = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 152, 160, 172))

# 第一行：poedb 剪影图标（原始白 / 上色）
$g.DrawString('poedb 32×32 剪影图（可着色）', $font, $white, 18, 14)
$items = @(
    @{ p = '_cache\icons_probe\wpn_lsword.png'; c = [System.Drawing.Color]::FromArgb(255, 230, 232, 236); t = 'dragonbone' },
    @{ p = '_cache\icons_probe\deco_lv1.png'; c = [System.Drawing.Color]::FromArgb(255, 120, 190, 255); t = 'Lv1' },
    @{ p = '_cache\icons_probe\deco_lv4.png'; c = [System.Drawing.Color]::FromArgb(255, 220, 170, 90); t = 'Lv4' },
    @{ p = '_cache\icons_probe\armor_head.png'; c = [System.Drawing.Color]::FromArgb(255, 190, 200, 215); t = 'head' }
)
$x = 24
foreach ($it in $items) {
    $b = Tint $it.p $it.c 56
    $g.DrawImage($b, $x, 46, 56, 56)
    $g.DrawString($it.t, $small, $dim, $x, 108)
    $b.Dispose()
    $x += 82
}

# 第二行：mhw-db 彩色图标对照
$g.DrawString('对照：mhw-db 彩色 icon（仅 1299 把普通武器有）', $font, $white, 18, 140)
if (Test-Path '_cache\icons_probe\mhwdb_wpn_icon.png') {
    $src = [System.Drawing.Image]::FromFile((Resolve-Path '_cache\icons_probe\mhwdb_wpn_icon.png'))
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.DrawImage($src, 24, 172, 56, 56)
    $g.DrawString("$($src.Width)×$($src.Height)", $small, $dim, 24, 232)
    $src.Dispose()
}

$g.Dispose()
$out = 'E:\Project\MHW_Helper\docs\图标来源对比.png'
$canvas.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$canvas.Dispose()
"saved $out"
