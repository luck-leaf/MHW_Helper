# 单个 kiranico 物品页解析器（供 kiranico_items.ps1 复用，也用于单页调试）
param(
    [Parameter(Mandatory = $true)][string]$Url
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

function Get-CleanText([string]$s) {
    $s = [regex]::Replace($s, '<img[^>]*>', ' ')
    $s = [regex]::Replace($s, '<[^>]+>', ' ')
    $s = [System.Net.WebUtility]::HtmlDecode($s)
    $s = $s.Replace('&starf;', '★').Replace('&star;', '★')
    $s = [regex]::Replace($s, '\s+', ' ')
    return $s.Trim()
}

function Get-Cells([string]$rowHtml) {
    $out = @()
    foreach ($m in [regex]::Matches($rowHtml, '<td[^>]*>([\s\S]*?)</td>')) {
        $out += , (Get-CleanText $m.Groups[1].Value)
    }
    return $out
}

function Get-LinkIn([string]$html) {
    $m = [regex]::Match($html, '<a href="([^"]*)"[^>]*>')
    if (-not $m.Success) { return $null }
    return $m.Groups[1].Value
}

$ua = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0 Safari/537.36'
$resp = Invoke-WebRequest -Uri $Url -Headers @{ 'User-Agent' = $ua } -TimeoutSec 60
$html = $resp.Content

$obj = [ordered]@{}
$obj.id = ([regex]::Match($Url, '/items/([A-Za-z0-9]+)/')).Groups[1].Value
$obj.url = $Url
$obj.name = (Get-CleanText ([regex]::Match($html, '<title>([\s\S]*?) - MH:World').Groups[1].Value))
$mIcon = [regex]::Match($html, 'property="og:image" content="([^"]+)"')
$obj.icon = if ($mIcon.Success) { $mIcon.Groups[1].Value } else { '' }

# 说明文
$mDesc = [regex]::Match($html, '<div class="project-info">[\s\S]*?<div class="col-sm-6">([\s\S]*?)</div>')
$obj.desc = if ($mDesc.Success) { Get-CleanText $mDesc.Groups[1].Value } else { '' }

# 稀有度 / 最大 / 买 / 卖
$mRar = [regex]::Match($html, '<strong>稀有度(\d+)</strong>')
$obj.rarity = if ($mRar.Success) { [int]$mRar.Groups[1].Value } else { 0 }
$mMax = [regex]::Match($html, '<strong>×([\d,]+)</strong>')
$obj.maxCarry = if ($mMax.Success) { [int]($mMax.Groups[1].Value -replace ',', '') } else { 0 }
$money = [regex]::Matches($html, '<strong>([\d,]+)金</strong>')
$obj.buy = if ($money.Count -ge 1) { [int]($money[0].Groups[1].Value -replace ',', '') } else { 0 }
$obj.sell = if ($money.Count -ge 2) { [int]($money[1].Groups[1].Value -replace ',', '') } else { 0 }

# 按 element-header 切段
$hdrs = [regex]::Matches($html, '<h6 class="element-header">([\s\S]*?)</h6>')
$sections = @{}
for ($i = 0; $i -lt $hdrs.Count; $i++) {
    $title = Get-CleanText $hdrs[$i].Groups[1].Value
    $start = $hdrs[$i].Index + $hdrs[$i].Length
    $end = if ($i + 1 -lt $hdrs.Count) { $hdrs[$i + 1].Index } else { $html.Length }
    $body = $html.Substring($start, $end - $start)
    if ($title -like 'Where to find*') { $sections['where'] = $body }
    elseif ($title -like 'What*is used for*') { $sections['used'] = $body }
}

$drops = New-Object System.Collections.ArrayList
if ($sections.ContainsKey('where')) {
    foreach ($rowM in [regex]::Matches($sections['where'], '<tr>([\s\S]*?)</tr>')) {
        $rowHtml = $rowM.Groups[1].Value
        $cells = Get-Cells $rowHtml
        if ($cells.Count -lt 4) { continue }
        $href = Get-LinkIn $rowHtml
        $d = [ordered]@{}
        if ($href -and $href -like '/zh/monsters/*') {
            $d.kind = 'monster'
            $d.rank = $cells[0]
            $d.name = $cells[1]
            $d.ref = ([regex]::Match($href, '/monsters/([A-Za-z0-9]+)/')).Groups[1].Value
            $d.mode = $cells[2]
        }
        elseif ($href -and $href -like '/zh/quests/*') {
            $d.kind = 'quest'
            $d.rank = ''
            $d.name = $cells[0]
            $d.ref = ([regex]::Match($href, '/quests/([A-Za-z0-9]+)/')).Groups[1].Value
            $d.mode = $cells[1]
        }
        elseif ($rowHtml -match '随从探险队') {
            $d.kind = 'tailrider'
            $d.rank = $cells[0]
            $d.name = $cells[1]
            $d.stars = $cells[2]
            $d.mode = '随从探险队'
        }
        else {
            $d.kind = 'gather'
            $d.rank = $cells[0]
            $d.name = $cells[1]
            $d.mode = $cells[2]
        }
        for ($c = $cells.Count - 1; $c -ge 0; $c--) {
            if ($cells[$c] -match '^×(\d+)$') { $d.count = [int]$Matches[1]; break }
        }
        for ($c = $cells.Count - 1; $c -ge 0; $c--) {
            if ($cells[$c] -match '^(\d+)%$') { $d.rate = [int]$Matches[1]; break }
        }
        if (-not $d.Contains('count')) { $d.count = 1 }
        if (-not $d.Contains('rate')) { $d.rate = 0 }
        [void]$drops.Add([pscustomobject]$d)
    }
}
$obj.drops = @($drops)

$uses = New-Object System.Collections.ArrayList
if ($sections.ContainsKey('used')) {
    foreach ($tblM in [regex]::Matches($sections['used'], '<table[\s\S]*?</table>')) {
        $tbl = $tblM.Value
        $thM = [regex]::Match($tbl, '<th[^>]*>([\s\S]*?)</th>')
        $kindText = if ($thM.Success) { Get-CleanText $thM.Groups[1].Value } else { '' }
        $kind = switch -Wildcard ($kindText) {
            '武器*' { 'weapon' }
            '防具*' { 'armor' }
            '护石*' { 'charm' }
            default { 'other' }
        }
        foreach ($rowM in [regex]::Matches($tbl, '<tr>([\s\S]*?)</tr>')) {
            $rowHtml = $rowM.Groups[1].Value
            if ($rowHtml -notmatch '<td') { continue }
            $cells = Get-Cells $rowHtml
            if ($cells.Count -lt 2) { continue }
            $href = Get-LinkIn $rowHtml
            $u = [ordered]@{ kind = $kind; name = $cells[0] }
            if ($href) {
                $u.ref = ([regex]::Match($href, '/(weapons|armorseries|charms)/([A-Za-z0-9]+)/')).Groups[2].Value
                $u.refKind = ([regex]::Match($href, '/(weapons|armorseries|charms)/')).Groups[1].Value
            }
            # kiranico 把护石混排在防具表里，且部分护石无链接
            if ($u.kind -eq 'armor' -and $u.name -match '护石') { $u.kind = 'charm' }
            $u.count = if ($cells[-1] -match '(\d+)') { [int]$Matches[1] } else { 1 }
            [void]$uses.Add([pscustomobject]$u)
        }
    }
}
$obj.uses = @($uses)

[pscustomobject]$obj
