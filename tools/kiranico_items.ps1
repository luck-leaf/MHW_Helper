# 批量抓取 kiranico 素材详情（items?type=1）
# 用法: pwsh -NoProfile -File tools\kiranico_items.ps1 -Throttle 6 -Out ..\src\MhwSave.Core\Data\materials.json
param(
    [int]$Throttle = 6,
    [int]$Limit = 0,
    [string]$Out = (Join-Path $PSScriptRoot '..\src\MhwSave.Core\Data\materials.json')
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$base = 'https://mhworld.kiranico.com'
$ua = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0 Safari/537.36'

$parseScript = Join-Path $PSScriptRoot 'kiranico_parse.ps1'

Write-Host "[1/3] 拉取素材索引 ..."
$listHtml = (Invoke-WebRequest -Uri "$base/zh/items?type=1" -Headers @{ 'User-Agent' = $ua } -TimeoutSec 60).Content
$urls = New-Object System.Collections.Generic.List[string]
$seen = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($m in [regex]::Matches($listHtml, 'href="(/zh/items/[A-Za-z0-9]+/[^"]+)"')) {
    $path = $m.Groups[1].Value
    if ($seen.Add($path)) { $urls.Add("$base$path") }
}
if ($Limit -gt 0 -and $urls.Count -gt $Limit) { $urls = $urls.GetRange(0, $Limit) }
Write-Host "      共 $($urls.Count) 条"

Write-Host "[2/3] 并发抓取 (Throttle=$Throttle) ..."
$chunkSize = [math]::Ceiling($urls.Count / [math]::Max(1, $Throttle))
$jobs = @()
for ($i = 0; $i -lt $urls.Count; $i += $chunkSize) {
    $end = [math]::Min($i + $chunkSize, $urls.Count) - 1
    $chunk = $urls.GetRange($i, $end - $i + 1)
    $jobs += Start-ThreadJob -ScriptBlock {
        param($list, $script, $uaHeader)
        $out = New-Object System.Collections.ArrayList
        foreach ($u in $list) {
            $ok = $false
            for ($t = 0; $t -lt 3 -and -not $ok; $t++) {
                try {
                    $o = & $script -Url $u
                    [void]$out.Add($o)
                    $ok = $true
                }
                catch {
                    Start-Sleep -Milliseconds (500 * (1 + $t))
                }
            }
            if (-not $ok) { Write-Warning "FAIL $u" }
            Start-Sleep -Milliseconds 40
        }
        return $out
    } -ArgumentList $chunk, $parseScript, $ua
}
$all = New-Object System.Collections.ArrayList
foreach ($job in $jobs) {
    $res = Receive-Job -Job $job -Wait -AutoRemoveJob
    foreach ($r in $res) { if ($null -ne $r) { [void]$all.Add($r) } }
    Write-Host "      作业完成，累计 $($all.Count)"
}

Write-Host "[3/3] 归一化并写出 ..."
$order = @{}
for ($i = 0; $i -lt $urls.Count; $i++) { $order[$urls[$i]] = $i }

# 紧凑格式（体积优先，C# 端按位置解析，见 MaterialStore.Read）
# 每条: [id, name, desc, rarity, maxCarry, buy, sell, drops[], uses[]]
# drops 行: [kind, rank, name, mode, count, rate]   kind: g=采集 m=怪物 q=任务 t=随从
# uses  行: [kind, name, count]                     kind: w=武器 a=防具 c=护石 o=其它
$kindMap = @{ 'gather' = 'g'; 'monster' = 'm'; 'quest' = 'q'; 'tailrider' = 't' }
$useMap = @{ 'weapon' = 'w'; 'armor' = 'a'; 'charm' = 'c'; 'other' = 'o' }

$normalized = New-Object System.Collections.ArrayList
foreach ($o in ($all | Sort-Object { $order[$_.url] })) {
    $drops = New-Object System.Collections.ArrayList
    foreach ($d in $o.drops) {
        [void]$drops.Add(@($kindMap[$d.kind], [string]$d.rank, [string]$d.name, [string]$d.mode, [int]$d.count, [int]$d.rate))
    }
    $uses = New-Object System.Collections.ArrayList
    foreach ($u in $o.uses) {
        [void]$uses.Add(@($useMap[$u.kind], [string]$u.name, [int]$u.count))
    }
    [void]$normalized.Add(@($o.id, $o.name, $o.desc, [int]$o.rarity, [int]$o.maxCarry, [int]$o.buy, [int]$o.sell, $drops.ToArray(), $uses.ToArray()))
}

$json = ConvertTo-Json -InputObject $normalized.ToArray() -Depth 8 -Compress
[System.IO.File]::WriteAllText($Out, $json, (New-Object System.Text.UTF8Encoding($false)))
$size = (Get-Item $Out).Length
Write-Host "      写出 $($normalized.Count) 条 → $Out ($([math]::Round($size/1MB,2)) MB)"
