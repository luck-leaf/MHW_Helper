# 构建图标资源：解析 kiranico 抓取页 → 匹配本地库名称 → 下载图标 → 缩放/裁剪 → 去重打包成嵌入资源。
# 产物：src\MhwSave.Core\Data\icons.zip（{hash}.png）+ src\MhwSave.Core\Data\iconmap.json（类别 -> DB 名称 -> 文件名）
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path -Parent $PSScriptRoot
$raw = Join-Path $root '_cache\icons_raw'
$dlDir = Join-Path $root '_cache\icons_dl'
$pngDir = Join-Path $root '_cache\icons_png'
$data = Join-Path $root 'src\MhwSave.Core\Data'
New-Item -ItemType Directory -Force -Path $dlDir, $pngDir | Out-Null
$Hdr = @{ 'User-Agent' = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)' }
$IconBase = 'https://cdn.kiranico.net/file/kiranico/mhworld-web/images/'
$IconSize = 64

function Decode-Html([string]$s) {
    $s = $s -replace '&amp;', '&' -replace '&lt;', '<' -replace '&gt;', '>' -replace '&#039;', "'" -replace '&quot;', '"' -replace '&middot;', '·'
    $s = [regex]::Replace($s, '&#(\d+);', { param($m) [string][char][int]$m.Groups[1].Value })
    return ($s -replace '\s+', ' ').Trim()
}
function Norm([string]$s) { return (($s -replace '\s+', '')).Trim() }
function RomanToDigit([string]$n) {
    $map = @{ 'I'='1'; 'II'='2'; 'III'='3'; 'IV'='4'; 'V'='5'; 'VI'='6'; 'VII'='7'; 'VIII'='8'; 'IX'='9'; 'X'='10'; 'XI'='11'; 'XII'='12' }
    if ($n -match '^(.*?)([IVX]+)$') {
        $r = $Matches[2]
        if ($map.ContainsKey($r)) { return $Matches[1] + $map[$r] }
    }
    return $n
}

# ───────── 1) 解析 kiranico 页面 ─────────
$kw = @{}; $ka = @{}; $kc = @{}; $kd = @{}; $ki = @{}
function PutMap([hashtable]$h, [string]$name, [string]$icon) {
    $name = Norm (Decode-Html $name)
    if ([string]::IsNullOrWhiteSpace($name) -or [string]::IsNullOrWhiteSpace($icon)) { return }
    if (-not $h.ContainsKey($name)) { $h[$name] = $icon }
}

for ($t = 1; $t -le 14; $t++) {
    $f = Join-Path $raw "weapons_$t.html"
    if (-not (Test-Path $f)) { continue }
    $html = Get-Content $f -Raw -Encoding utf8
    foreach ($m in [regex]::Matches($html, 'wp/icon/(?<type>[a-z]+)/(?<id>[A-Za-z0-9]+)\.png"[^>]*>\s*<span>\s*<div>\s*<a href="[^"]*">(?<name>[^<]+)</a>')) {
        PutMap $kw $m.Groups['name'].Value ("wp/icon/{0}/{1}.png" -f $m.Groups['type'].Value, $m.Groups['id'].Value)
    }
}
function Read-ItemPage([string]$file, [bool]$allDeco) {
    $f = Join-Path $raw $file
    if (-not (Test-Path $f)) { return }
    $html = Get-Content $f -Raw -Encoding utf8
    foreach ($m in [regex]::Matches($html, 'href="/zh/items/[A-Za-z0-9]+/[^"]*"[^>]*>\s*<img[^>]*src="[^"]*(?<file>itm/icon/(?<name>[A-Za-z0-9_]+)\.png)"[^>]*>\s*<span>(?<name2>[^<]+)</span>')) {
        $icon = 'itm/icon/' + $m.Groups['name'].Value + '.png'
        $nm = $m.Groups['name2'].Value
        $isDeco = $allDeco -or ($m.Groups['name'].Value -match '^(66|67|68|69|72)_' -and $nm -match '【\d】')
        if ($isDeco) { PutMap $kd $nm $icon } else { PutMap $ki $nm $icon }
    }
}
for ($t = 1; $t -le 5; $t++) { Read-ItemPage "items_$t.html" $false }
Read-ItemPage 'decorations.html' $true

$skillFiles = Get-ChildItem $raw -Filter 'skill_*.html'
foreach ($sf in $skillFiles) {
    $html = Get-Content $sf.FullName -Raw -Encoding utf8
    foreach ($m in [regex]::Matches($html, 'am/icon/(?<part>[a-z]+)/(?<id>[A-Za-z0-9]+)\.png"[^>]*>\s*(?<name>[^<]+?)\s*<div>')) {
        $part = $m.Groups['part'].Value
        $icon = "am/icon/$part/$($m.Groups['id'].Value).png"
        if ($part -eq 'acc') { PutMap $kc $m.Groups['name'].Value $icon } else { PutMap $ka $m.Groups['name'].Value $icon }
    }
}
Write-Host ("kiranico 解析：weapons={0} armors={1} charms={2} decos={3} items={4} (skill页={5})" -f $kw.Count, $ka.Count, $kc.Count, $kd.Count, $ki.Count, $skillFiles.Count)

# ───────── 2) 映射到本地库名称 ─────────
# 结果：kind -> 有序字典(DB 名称 -> 图标相对路径)
$resolved = @{
    weapons = [ordered]@{}; armors = [ordered]@{}; charms = [ordered]@{}
    decos = [ordered]@{}; items = [ordered]@{}
}
$misses = @{ weapons = @(); armors = @(); charms = @(); decos = @(); items = @() }

$w = Get-Content (Join-Path $data 'weapons.json') -Raw -Encoding utf8 | ConvertFrom-Json
foreach ($x in $w) {
    $n = Norm $x.name
    $cands = @($n, (RomanToDigit $n))
    $hit = $null
    foreach ($c in $cands) { if ($kw.ContainsKey($c)) { $hit = $kw[$c]; break } }
    if ($hit) { $resolved.weapons[$x.name] = $hit } else { $misses.weapons += $x.name }
}
$a = Get-Content (Join-Path $data 'armors.json') -Raw -Encoding utf8 | ConvertFrom-Json
foreach ($set in $a) {
    foreach ($p in $set.pieces) {
        $n = Norm $p.name
        if ($ka.ContainsKey($n)) { $resolved.armors[$p.name] = $ka[$n] }
        elseif ($ka.ContainsKey($n + '阿尔法')) { $resolved.armors[$p.name] = $ka[$n + '阿尔法'] }
        else { $misses.armors += $p.name }
    }
}
$c = Get-Content (Join-Path $data 'charms.json') -Raw -Encoding utf8 | ConvertFrom-Json
foreach ($x in $c) {
    $n = Norm $x.name
    if ($kc.ContainsKey($n)) { $resolved.charms[$x.name] = $kc[$n] } else { $misses.charms += $x.name }
}
$d = Get-Content (Join-Path $data 'decorations.json') -Raw -Encoding utf8 | ConvertFrom-Json
foreach ($x in $d) {
    $n = Norm $x.cn
    if ($kd.ContainsKey($n)) { $resolved.decos[$x.cn] = $kd[$n] } else { $misses.decos += $x.cn }
}
$m = Get-Content (Join-Path $data 'materials.json') -Raw -Encoding utf8 | ConvertFrom-Json
foreach ($x in $m) {
    $nm = [string]$x[1]
    $n = Norm $nm
    if ($ki.ContainsKey($n)) { $resolved.items[$nm] = $ki[$n] } else { $misses.items += $nm }
}
Write-Host ("匹配：weapons={0}/{1} armors={2}/{3} charms={4}/{5} decos={6}/{7} items={8}/{9}" -f `
    $resolved.weapons.Count, $w.Count, $resolved.armors.Count, ($a | ForEach-Object { $_.pieces }).Count, `
    $resolved.charms.Count, $c.Count, $resolved.decos.Count, $d.Count, $resolved.items.Count, $m.Count)
foreach ($k in 'weapons','armors','charms','decos','items') {
    if ($misses[$k].Count -gt 0) {
        Write-Host ("  {0} 未匹配 {1} 条，例：" -f $k, $misses[$k].Count)
        ($misses[$k] | Select-Object -First 8 | ForEach-Object { "    - $_" }) | ForEach-Object { Write-Host $_ }
    }
}

# ───────── 3) 下载去重后的图标源文件 ─────────
$allPaths = [System.Collections.Generic.HashSet[string]]::new()
foreach ($k in $resolved.Keys) {
    foreach ($v in $resolved[$k].Values) { [void]$allPaths.Add($v) }
}
$pathToFile = @{}
foreach ($p in $allPaths) { $pathToFile[$p] = ($p -replace '/', '_') }
Write-Host "需要下载的图标源文件：$($allPaths.Count)"

$toFetch = @($allPaths | Where-Object { $f = Join-Path $dlDir $pathToFile[$_]; -not (Test-Path $f) -or (Get-Item $f).Length -lt 100 })
Write-Host "其中未缓存：$($toFetch.Count)"
if ($toFetch.Count -gt 0) {
    $toFetch | ForEach-Object -Parallel {
        $p = $_; $dir = $using:dlDir; $file = Join-Path $dir ($p -replace '/', '_'); $base = $using:IconBase; $hdr = $using:Hdr
        for ($try = 1; $try -le 3; $try++) {
            try {
                Invoke-WebRequest -Uri ($base + $p) -OutFile $file -Headers $hdr -TimeoutSec 30
                if ((Get-Item $file).Length -gt 0) { return }
            } catch {
                Start-Sleep -Milliseconds (300 * $try)
            }
        }
        Write-Host "FAIL $p"
    } -ThrottleLimit 12
}
$fetched = @(Get-ChildItem $dlDir -File | Where-Object { $_.Length -gt 0 })
Write-Host "已缓存图标文件：$($fetched.Count) 个，合计 $([math]::Round(($fetched | Measure-Object Length -Sum).Sum/1MB,1)) MB"

# ───────── 4) 处理图片 + 去重 ─────────
$sha = [System.Security.Cryptography.SHA1]::Create()
$hashCache = @{}
function Get-IconHash([string]$iconPath, [string]$kind) {
    if ($hashCache.ContainsKey($iconPath)) { return $hashCache[$iconPath] }
    $src = Join-Path $dlDir ($iconPath -replace '/', '_')
    if (-not (Test-Path $src)) { return $null }
    $outFile = $null
    if ($kind -eq 'items' -or $kind -eq 'decos') {
        # 物品/珠子图标本来就是 64x64，直接沿用原字节
        $bytes = [System.IO.File]::ReadAllBytes($src)
    } else {
        $img = [System.Drawing.Image]::FromFile($src)
        try {
            $bmp = [System.Drawing.Bitmap]::new($IconSize, $IconSize, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $g = [System.Drawing.Graphics]::FromImage($bmp)
            $g.Clear([System.Drawing.Color]::Transparent)
            $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
            $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
            # 防具图标是 (男|女) 两件并排的 96x96：裁左半边，得到单件图标
            $sx = 0; $sy = 0; $sw = $img.Width; $sh = $img.Height
            if ($kind -eq 'armors' -and $img.Width -eq $img.Height -and $img.Width -ge 80) {
                $sw = [int]($img.Width / 2)
            }
            $scale = [Math]::Min($IconSize / $sw, $IconSize / $sh)
            $dw = [float]($sw * $scale); $dh = [float]($sh * $scale)
            $dx = [float](($IconSize - $dw) / 2); $dy = [float](($IconSize - $dh) / 2)
            $g.DrawImage($img, [System.Drawing.RectangleF]::new($dx, $dy, $dw, $dh), [System.Drawing.RectangleF]::new($sx, $sy, $sw, $sh), [System.Drawing.GraphicsUnit]::Pixel)
            $g.Dispose()
            $ms = [System.IO.MemoryStream]::new()
            $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
            $bytes = $ms.ToArray()
            $ms.Dispose(); $bmp.Dispose()
        } finally { $img.Dispose() }
    }
    $h = ([BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-', '').ToLowerInvariant().Substring(0, 16)
    $pngPath = Join-Path $pngDir "$h.png"
    if (-not (Test-Path $pngPath)) { [System.IO.File]::WriteAllBytes($pngPath, $bytes) }
    $hashCache[$iconPath] = "$h.png"
    return "$h.png"
}

$iconMap = [ordered]@{}
$totalBytes = 0; $unique = 0
foreach ($kind in 'weapons','armors','charms','decos','items') {
    $km = [ordered]@{}
    foreach ($kv in $resolved[$kind].GetEnumerator()) {
        $hash = Get-IconHash $kv.Value $kind
        if ($hash) { $km[$kv.Key] = $hash }
    }
    $iconMap[$kind] = $km
    Write-Host ("生成 {0}：{1} 条" -f $kind, $km.Count)
}

# ───────── 5) 打包 zip + 写 iconmap.json ─────────
$zipPath = Join-Path $data 'icons.zip'
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
$zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
$usedHashes = [System.Collections.Generic.HashSet[string]]::new()
foreach ($k in $iconMap.Keys) { foreach ($v in $iconMap[$k].Values) { [void]$usedHashes.Add($v) } }
foreach ($h in ($usedHashes | Sort-Object)) {
    $entry = $zip.CreateEntry($h, [System.IO.Compression.CompressionLevel]::NoCompression)
    $es = $entry.Open()
    $bytes = [System.IO.File]::ReadAllBytes((Join-Path $pngDir $h))
    $es.Write($bytes, 0, $bytes.Length)
    $es.Dispose()
    $totalBytes += $bytes.Length
}
$zip.Dispose()
$unique = $usedHashes.Count
$mapPath = Join-Path $data 'iconmap.json'
[System.IO.File]::WriteAllText($mapPath, ($iconMap | ConvertTo-Json -Depth 4 -Compress), [System.Text.UTF8Encoding]::new($false))
Write-Host ("完成：去重图标 {0} 张，{1} MB；icons.zip = {2} KB；iconmap.json = {3} KB" -f $unique, [math]::Round($totalBytes/1MB,2), [math]::Round((Get-Item $zipPath).Length/1KB), [math]::Round((Get-Item $mapPath).Length/1KB))