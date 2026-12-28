# 把 tools/GlyphIconGen 渲染出的字形图标（_cache\icons_glyph_png）并入 Core 的 icons.zip + iconmap.json
# 规则：
#   weapons.<武器名>  -> g_weapon_<类型>_<稀有度>.png（替换原来的武器美术小图）
#   armors.<防具件名> -> g_armor_<部位>_<稀有度>.png（替换原来的防具美术小图）
#   sets.<套装名>     -> g_armor_Set_<稀有度>.png（新增，百科防具套装 / 套装详情用）
#   charms / decos / items 保持原样不动。
# 可重入：旧的 g_*.png 会先被清掉再重新加入。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dataDir = Join-Path $root 'src\MhwSave.Core\Data'
$glyphDir = Join-Path $root '_cache\icons_glyph_png'
$zipPath = Join-Path $dataDir 'icons.zip'
$mapPath = Join-Path $dataDir 'iconmap.json'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

# 值必须与 _cache\icons_glyph_png 里文件名去掉下划线后的写法一致（weapon_<值>_<稀有度>.png）
$typeMap = @{
    bow = 'Bow'; c_axe = 'ChargeBlade'; g_lance = 'Gunlance'; hammer = 'Hammer'; hbg = 'HeavyBowgun'
    l_sword = 'GreatSword'; lance = 'Lance'; lbg = 'LightBowgun'; rod = 'InsectGlaive'
    s_axe = 'SwitchAxe'; sword = 'SwordShield'; tachi = 'LongSword'; w_sword = 'DualBlades'; whistle = 'HuntingHorn'
}
$partMap = @{ head = 'Helm'; chest = 'Chest'; arms = 'Arms'; waist = 'Torso'; legs = 'Legs' }

function Clamp-Rank([int]$r) { if ($r -lt 1) { 1 } elseif ($r -gt 12) { 12 } else { $r } }

$weapons = Get-Content (Join-Path $dataDir 'weapons.json') -Raw -Encoding utf8 | ConvertFrom-Json
$sets = Get-Content (Join-Path $dataDir 'armors.json') -Raw -Encoding utf8 | ConvertFrom-Json

$wMap = [ordered]@{}
foreach ($w in $weapons) {
    $t = $typeMap[[string]$w.type]
    if (-not $t) { continue }
    $wMap[[string]$w.name] = "g_weapon_${t}_$('{0:D2}' -f (Clamp-Rank ([int]$w.rarity))).png"
}
$aMap = [ordered]@{}
$sMap = [ordered]@{}
foreach ($s in $sets) {
    $rank = Clamp-Rank ([int]$s.rarity)
    $sMap[[string]$s.name] = "g_armor_Set_$('{0:D2}' -f $rank).png"
    foreach ($p in $s.pieces) {
        $pt = $partMap[[string]$p.part]
        if (-not $pt) { continue }
        $aMap[[string]$p.name] = "g_armor_${pt}_$('{0:D2}' -f $rank).png"
    }
}

# 1) 旧 map 里保留 charms / decos / items
$old = Get-Content $mapPath -Raw -Encoding utf8 | ConvertFrom-Json
$newMap = [ordered]@{
    weapons = $wMap
    armors  = $aMap
    sets    = $sMap
    charms  = $old.charms
    decos   = $old.decos
    items   = $old.items
}
$json = $newMap | ConvertTo-Json -Depth 5 -Compress
[System.IO.File]::WriteAllText($mapPath, $json, [System.Text.UTF8Encoding]::new($false))

# 2) 重建 zip：只保留仍被 charms/decos/items 引用的旧条目（武器/防具美术小图已换成字形图，不再打包），再加入全部字形 PNG
$need = [System.Collections.Generic.HashSet[string]]::new()
foreach ($k in 'charms', 'decos', 'items') { $old.$k.PSObject.Properties | ForEach-Object { [void]$need.Add([string]$_.Value) } }
$glyphs = Get-ChildItem $glyphDir -Filter *.png
$tmp = "$zipPath.new"
if (Test-Path $tmp) { Remove-Item $tmp -Force }
$oldZip = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
$newZip = [System.IO.Compression.ZipFile]::Open($tmp, [System.IO.Compression.ZipArchiveMode]::Create)
$keep = 0; $added = 0
foreach ($e in $oldZip.Entries) {
    if ($e.FullName -like 'g_*' -or -not $need.Contains($e.FullName)) { continue }
    $ne = $newZip.CreateEntry($e.FullName, [System.IO.Compression.CompressionLevel]::NoCompression)
    $in = $e.Open(); $out = $ne.Open(); $in.CopyTo($out); $out.Dispose(); $in.Dispose()
    $keep++
}
foreach ($f in $glyphs) {
    $ne = $newZip.CreateEntry("g_$($f.Name)", [System.IO.Compression.CompressionLevel]::NoCompression)
    $out = $ne.Open(); $bytes = [System.IO.File]::ReadAllBytes($f.FullName); $out.Write($bytes, 0, $bytes.Length); $out.Dispose()
    $added++
}
$oldZip.Dispose(); $newZip.Dispose()
Move-Item $tmp $zipPath -Force

"weapons=$($wMap.Count) armors=$($aMap.Count) sets=$($sMap.Count) | zip kept=$keep glyphAdded=$added sizeKB=$([math]::Round((Get-Item $zipPath).Length/1KB)) mapKB=$([math]::Round((Get-Item $mapPath).Length/1KB))"