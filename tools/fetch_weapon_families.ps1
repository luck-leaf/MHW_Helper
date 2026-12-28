# 从 kiranico 武器页抓取每把武器所属的「XX衍生」分组（页面 h6.element-header 为分组名，其后武器链接为成员）
# 用法：pwsh -File tools\fetch_weapon_families.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$cacheDir = Join-Path $root '_cache\kiranico_weapons'
New-Item -ItemType Directory -Force -Path $cacheDir | Out-Null
$ProgressPreference = 'SilentlyContinue'

function Convert-Num([string]$s) {
    if ($s -match '^(.*?)(I{1,3}|IV|V|VI{0,3}|IX|X)$') {
        $map = @{ I='1'; II='2'; III='3'; IV='4'; V='5'; VI='6'; VII='7'; VIII='8'; IX='9'; X='10' }
        return $Matches[1] + $map[$Matches[2]]
    }
    return $s
}
function Norm([string]$n) {
    $s = $n.Trim()
    $s = $s -replace '[\s\u3000]', ''
    $s = $s -replace '[\u30fb\u2027\uff65\uff0e\u2022]', '·'
    $s = $s -replace '＋', '+'
    $s = $s -replace '（', '(' -replace '）', ')'
    $s = Convert-Num $s
    return $s
}

# 1. 列表页索引：规范化名 -> 详情页 URL
$index = @{}
foreach ($f in Get-ChildItem (Join-Path $root '_cache\icons_raw\weapons_*.html')) {
    $h = Get-Content $f.FullName -Raw -Encoding utf8
    foreach ($m in [regex]::Matches($h, '<a href="(/zh/weapons/[^"]+)">([^<]+)</a>')) {
        $k = Norm $m.Groups[2].Value
        if (-not $index.ContainsKey($k)) { $index[$k] = 'https://mhworld.kiranico.com' + $m.Groups[1].Value }
    }
}
"index=$($index.Count)"

# 2. DB 武器
$weapons = @(Get-Content (Join-Path $root 'src\MhwSave.Core\Data\weapons.json') -Raw -Encoding utf8 | ConvertFrom-Json)
$dbByNorm = @{}
foreach ($w in $weapons) {
    $k = Norm $w.name
    if (-not $dbByNorm.ContainsKey($k)) { $dbByNorm[$k] = [System.Collections.Generic.List[string]]::new() }
    if (-not $dbByNorm[$k].Contains($w.name)) { $dbByNorm[$k].Add($w.name) }
}
"db=$($weapons.Count) distinctNorm=$($dbByNorm.Count)"

$fetchOne = {
    $url = $_
    $ProgressPreference = 'SilentlyContinue'
    $id = ($url -split '/')[5]
    $file = Join-Path $using:cacheDir "$id.html"
    $html = $null
    if (Test-Path $file) {
        $len = (Get-Item $file).Length
        if ($len -gt 5000) { $html = [System.IO.File]::ReadAllText($file, [System.Text.Encoding]::UTF8) }
    }
    if (-not $html) {
        for ($try = 1; $try -le 3; $try++) {
            try {
                $r = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 40
                $html = $r.Content
                if ($html.Length -gt 5000) {
                    [System.IO.File]::WriteAllText($file, $html, [System.Text.UTF8Encoding]::new($false))
                    break
                }
            } catch {
                Start-Sleep -Milliseconds (500 * $try)
            }
        }
    }
    if (-not $html) { return [pscustomobject]@{ url = $url; family = $null; members = @() } }
    # 找到 h6="XX衍生" 之后、下一个 element 之前的所有武器链接
    $family = $null
    $members = @()
    $hm = [regex]::Match($html, '<h6 class="element-header">([^<]*衍生[^<]*)</h6>')
    if ($hm.Success) {
        $family = $hm.Groups[1].Value.Trim() -replace '衍生改$', '衍生'
        $start = $hm.Index + $hm.Length
        $next = [regex]::Match($html.Substring($start), '<(h6 class="element-header"|div class="element-wrapper")')
        $block = if ($next.Success) { $html.Substring($start, $next.Index) } else { $html.Substring($start, [Math]::Min(60000, $html.Length - $start)) }
        $mm = [regex]::Matches($block, '<a href="/zh/weapons/[^"]+">([^<]+)</a>')
        $members = @($mm | ForEach-Object { $_.Groups[1].Value.Trim() })
    }
    return [pscustomobject]@{ url = $url; family = $family; members = $members }
}

$assigned = @{}      # dbName -> family
$groupOf = @{}       # family -> member db names
$unmatched = [System.Collections.Generic.HashSet[string]]::new()
$fetched = 0
$noUrl = @()

$tried = [System.Collections.Generic.HashSet[string]]::new()
for ($round = 1; $round -le 60; $round++) {
    $seeds = [System.Collections.Generic.List[string]]::new()
    foreach ($w in $weapons) {
        if ($assigned.ContainsKey($w.name)) { continue }
        $k = Norm $w.name
        if ($index.ContainsKey($k)) {
            $u = $index[$k]
            if (-not $tried.Contains($u) -and -not $seeds.Contains($u)) { $seeds.Add($u) }
        }
    }
    if ($seeds.Count -gt 150) { $seeds = $seeds.GetRange(0, 150) }
    if ($seeds.Count -eq 0) { break }
    foreach ($s in $seeds) { [void]$tried.Add($s) }
    $results = $seeds | ForEach-Object -Parallel $fetchOne -ThrottleLimit 6
    $fetched += $seeds.Count
    $before = $assigned.Count
    foreach ($res in $results) {
        if (-not $res.family) { continue }
        foreach ($m in $res.members) {
            $k = Norm $m
            if ($dbByNorm.ContainsKey($k)) {
                foreach ($dn in $dbByNorm[$k]) {
                    if (-not $assigned.ContainsKey($dn)) {
                        $assigned[$dn] = $res.family
                        if (-not $groupOf.ContainsKey($res.family)) { $groupOf[$res.family] = [System.Collections.Generic.List[string]]::new() }
                        $groupOf[$res.family].Add($dn)
                    }
                }
            } else {
                [void]$unmatched.Add($m)
            }
        }
    }
    "round $round : seeds=$($seeds.Count) fetched=$fetched assigned=$($assigned.Count)/$($weapons.Count) delta=$($assigned.Count - $before) groups=$($groupOf.Count)"
}

$noUrl = @($weapons | Where-Object { -not $assigned.ContainsKey($_.name) } | ForEach-Object { $_.name })
"unassigned=$($noUrl.Count)"
$noUrl | Select-Object -First 40 | ForEach-Object { "  NOASSIGN: $_" }
"unmatched kiranico names=$($unmatched.Count)"
@($unmatched) | Sort-Object | Select-Object -First 60 | ForEach-Object { "  UNMATCHED: $_" }

$out = [ordered]@{
    assigned  = ($assigned.GetEnumerator() | Sort-Object Name | ForEach-Object { [ordered]@{ name = $_.Key; family = $_.Value } })
    groups    = ($groupOf.GetEnumerator() | Sort-Object Name | ForEach-Object { [ordered]@{ family = $_.Key; members = @($_.Value) } })
}
[System.IO.File]::WriteAllText((Join-Path $root '_cache\weapon_families_raw.json'), ($out | ConvertTo-Json -Depth 6), [System.Text.UTF8Encoding]::new($false))
"groups=$($groupOf.Count) saved"