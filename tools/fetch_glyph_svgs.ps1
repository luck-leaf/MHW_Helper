# 抓取 MHW 装备/武器类型字形图标 SVG（来源：https://github.com/OthelloRhin/MHW_Icons_SVG ，MIT）
# 做法：整包下载仓库 zip（一次请求，~0.5MB）→ 解压 → 只取需要的 252 个：
#   Hunter\Helm|Chest|Arms|Torso|Legs|Set|Charm × Rank_01..12  -> armor_<Part>_<NN>.svg（Torso 对应腰部）
#   Weapons\<类型> × Rank_01..12                                -> weapon_<Type>_<NN>.svg（类型名去掉下划线）
# 输出：_cache\icons_svg\*.svg，再用 tools\GlyphIconGen 栅格化、tools\build_glyph_icons.ps1 打包。
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path -Parent $PSScriptRoot
$dst = Join-Path $root '_cache\icons_svg'
$tmpZip = Join-Path $env:TEMP 'icons_svg_repo.zip'
$tmpDir = Join-Path $env:TEMP 'icons_svg_repo'
Invoke-WebRequest -Uri 'https://codeload.github.com/OthelloRhin/MHW_Icons_SVG/zip/refs/heads/master' -OutFile $tmpZip -UseBasicParsing -TimeoutSec 90
if (Test-Path $tmpDir) { Remove-Item $tmpDir -Recurse -Force }
Expand-Archive -Path $tmpZip -DestinationPath $tmpDir -Force
$repo = Join-Path $tmpDir 'MHW_Icons_SVG-master'
New-Item -ItemType Directory -Force -Path $dst | Out-Null
Get-ChildItem $dst -Filter *.svg -ErrorAction SilentlyContinue | Remove-Item -Force
$n = 0
foreach ($p in 'Helm', 'Chest', 'Arms', 'Torso', 'Legs', 'Set', 'Charm') {
    Get-ChildItem (Join-Path $repo "SVG\Hunter\$p") -Filter *.svg | ForEach-Object {
        Copy-Item $_.FullName (Join-Path $dst "armor_$(($_.BaseName -replace '_Rank_', '_')).svg"); $n++
    }
}
Get-ChildItem (Join-Path $repo 'SVG\Weapons') -Directory | ForEach-Object {
    $w = ($_.Name -replace '[^A-Za-z]+', '')
    Get-ChildItem $_.FullName -Filter *.svg | ForEach-Object {
        $rk = if ($_.BaseName -match '(\d+)$') { '{0:D2}' -f [int]$Matches[1] } else { '00' }
        Copy-Item $_.FullName (Join-Path $dst "weapon_${w}_$rk.svg"); $n++
    }
}
Remove-Item $tmpZip, $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "copied $n svg -> $dst"