# 生成 skillranks.json：每个技能的「每一级效果」中文文本
# 数据源：https://mhw.poedb.tw/chs/skill/<英文名>
#   页面里第二张表是「<技能> /最大等级」，表头 Level / 技能说明 / Parameters
# 输出：{ source, count, items: [ { name, slug, ranks: [ { level, text } ... ] } ] }
#   注意：skills.json 里「风漂龙之恩宠」有两条（Legiana Blessing / Legiana Favor），
#   所以主键必须能吃重名 —— 用数组输出，加载端先按 slug 匹配、再退回 name 匹配。
param(
    [string]$Root = 'E:\Project\MHW_Helper',
    [int]$DelayMs = 260
)

$ErrorActionPreference = 'Stop'

$skillsPath = Join-Path $Root 'src\MhwSave.Core\Data\skills.json'
$outPath    = Join-Path $Root 'src\MhwSave.Core\Data\skillranks.json'
$cacheDir   = Join-Path $Root '_cache\poedb_skill'
New-Item -ItemType Directory -Force -Path $cacheDir | Out-Null

$skills = Get-Content $skillsPath -Raw -Encoding utf8 | ConvertFrom-Json

function Clean-Text([string]$s) {
    if ($null -eq $s) { return '' }
    $s = $s -replace '<br\s*/?>', ' '
    $s = $s -replace '<[^>]+>', ''
    $s = $s -replace '&nbsp;', ' '
    $s = $s -replace '&amp;', '&'
    $s = $s -replace '&lt;', '<'
    $s = $s -replace '&gt;', '>'
    $s = $s -replace '&quot;', '"'
    $s = $s -replace '&#39;', "'"
    # poedb 用换行排版断句，中文里去掉换行直接连起来最顺
    $s = $s -replace '\r', '' -replace '\n', '' -replace '\s{2,}', ' '
    # poedb 用全角「／」并列两句（「…越高。／远距离武器…」），中文里换成「；」更顺；
    # 技能名内部的「真·利刃／弹丸节约」不带句号，不会被这条规则碰到
    $s = $s -replace '。／', '；'
    # 中文标点前后的排版空格去掉
    $s = $s -replace '([，。、；：！？）】」%％]) +', '$1'
    $s = $s -replace ' +([（【「])', '$1'
    return $s.Trim()
}

$items = New-Object System.Collections.ArrayList
$ok = 0; $miss = 0; $fail = 0
$i = 0

foreach ($sk in $skills) {
    $i++
    $name = [string]$sk.name
    $slug = [string]$sk.slug
    if ([string]::IsNullOrWhiteSpace($slug)) { $miss++; continue }

    $safe = ($slug -replace '[\\/:*?"<>|]', '_')
    $cache = Join-Path $cacheDir "$safe.html"
    $html = $null

    if (Test-Path $cache) {
        $html = Get-Content $cache -Raw -Encoding utf8
    } else {
        $url = 'https://mhw.poedb.tw/chs/skill/' + [uri]::EscapeDataString($slug)
        for ($try = 0; $try -lt 3; $try++) {
            try {
                $r = Invoke-WebRequest -Uri $url -TimeoutSec 40 -UserAgent 'Mozilla/5.0'
                if ($r.StatusCode -eq 200 -and $r.Content.Length -gt 2000) {
                    $html = $r.Content
                    $html | Out-File $cache -Encoding utf8
                    break
                }
            } catch {
                Start-Sleep -Milliseconds (500 * ($try + 1))
            }
        }
        Start-Sleep -Milliseconds $DelayMs
    }

    if ($null -eq $html) { $fail++; Write-Host ("[{0}/{1}] FAIL {2} ({3})" -f $i, $skills.Count, $name, $slug) -ForegroundColor DarkYellow; continue }

    # 定位「Level / 技能说明」表头之后的 tbody
    $m = [regex]::Match($html, '<th>\s*Level\s*</th>\s*<th>[^<]*</th>', 'IgnoreCase')
    if (-not $m.Success) {
        $miss++
        Write-Host ("[{0}/{1}] no level table: {2}" -f $i, $skills.Count, $name) -ForegroundColor DarkGray
        continue
    }
    $tail = $html.Substring($m.Index)
    $tb = [regex]::Match($tail, '<tbody>(.*?)</tbody>', 'Singleline,IgnoreCase')
    if (-not $tb.Success) { $miss++; continue }

    $ranks = New-Object System.Collections.ArrayList
    foreach ($tr in [regex]::Matches($tb.Groups[1].Value, '<tr>(.*?)</tr>', 'Singleline,IgnoreCase')) {
        $tds = [regex]::Matches($tr.Groups[1].Value, '<td>(.*?)</td>', 'Singleline,IgnoreCase')
        if ($tds.Count -lt 2) { continue }
        $lv = 0
        if (-not [int]::TryParse((Clean-Text $tds[0].Groups[1].Value), [ref]$lv)) { continue }
        $txt = Clean-Text $tds[1].Groups[1].Value
        if ($txt.Length -eq 0) { continue }
        [void]$ranks.Add([ordered]@{ level = $lv; text = $txt })
    }

    if ($ranks.Count -eq 0) { $miss++; continue }
    [void]$items.Add([ordered]@{ name = $name; slug = $slug; ranks = $ranks })
    $ok++
    if ($i % 20 -eq 0) { Write-Host ("  ... {0}/{1} (ok {2})" -f $i, $skills.Count, $ok) -ForegroundColor DarkGray }
}

$doc = [ordered]@{
    source = 'https://mhw.poedb.tw/chs/skill/{英文技能名}（每级「技能说明」列）'
    count  = $items.Count
    items  = $items
}
$json = $doc | ConvertTo-Json -Depth 6 -Compress
[System.IO.File]::WriteAllText($outPath, $json, (New-Object System.Text.UTF8Encoding($false)))

$size = (Get-Item $outPath).Length
Write-Host ("技能 {0} 条 · 有分级说明 {1} · 无表 {2} · 请求失败 {3}" -f $skills.Count, $ok, $miss, $fail) -ForegroundColor Cyan
Write-Host ("输出 {0}  ({1:N0} B)" -f $outPath, $size) -ForegroundColor Cyan
