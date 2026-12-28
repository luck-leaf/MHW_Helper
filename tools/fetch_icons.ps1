# 抓取 kiranico 列表页（武器/物品/珠子/技能页），缓存原始 HTML 到 _cache\icons_raw。
# 用法：pwsh -NoProfile -File tools\fetch_icons.ps1 [-Stage list|skills|all]
param([string]$Stage = 'all')

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$raw = Join-Path $root '_cache\icons_raw'
New-Item -ItemType Directory -Force -Path $raw | Out-Null
$Hdr = @{ 'User-Agent' = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)' }

function Get-Cached([string]$url, [string]$file) {
    $path = Join-Path $raw $file
    if (Test-Path -LiteralPath $path) {
        $len = (Get-Item -LiteralPath $path).Length
        if ($len -gt 5000) { return $false }   # 命中缓存
    }
    for ($try = 1; $try -le 3; $try++) {
        try {
            $resp = Invoke-WebRequest -Uri $url -TimeoutSec 45 -Headers $Hdr
            [System.IO.File]::WriteAllText($path, $resp.Content, [System.Text.Encoding]::UTF8)
            return $true
        } catch {
            if ($try -eq 3) { throw "FAIL $url : $($_.Exception.Message)" }
            Start-Sleep -Milliseconds (800 * $try)
        }
    }
    return $false
}

if ($Stage -eq 'all' -or $Stage -eq 'list') {
    $targets = @()
    for ($t = 1; $t -le 14; $t++) { $targets += @{ url = "https://mhworld.kiranico.com/zh/weapons?type=$t"; file = "weapons_$t.html" } }
    for ($t = 1; $t -le 5; $t++)  { $targets += @{ url = "https://mhworld.kiranico.com/zh/items?type=$t";  file = "items_$t.html" } }
    $targets += @{ url = 'https://mhworld.kiranico.com/zh/decorations'; file = 'decorations.html' }
    $targets += @{ url = 'https://mhworld.kiranico.com/zh/skilltrees';  file = 'skilltrees.html' }
    $n = 0
    foreach ($t in $targets) {
        $fresh = Get-Cached $t.url $t.file
        if ($fresh) { Start-Sleep -Milliseconds 120 }
        $n++
        Write-Host "[list $n/$($targets.Count)] $($t.file) $(if($fresh){'下载'}else{'缓存'})"
    }
}

if ($Stage -eq 'all' -or $Stage -eq 'skills') {
    $st = Get-Content (Join-Path $raw 'skilltrees.html') -Raw -Encoding utf8
    $links = [regex]::Matches($st, 'href="(/zh/skilltrees/[A-Za-z0-9]+/[^"]+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
    Write-Host "skill pages: $($links.Count)"
    $i = 0
    foreach ($l in $links) {
        $i++
        $id = if ($l -match '/skilltrees/([A-Za-z0-9]+)/') { $Matches[1] } else { $null }
        if (-not $id) { continue }
        $fresh = Get-Cached ("https://mhworld.kiranico.com" + $l) "skill_$id.html"
        if ($fresh) { Start-Sleep -Milliseconds 80 }
        if ($i % 25 -eq 0) { Write-Host "[skill $i/$($links.Count)] $id $(if($fresh){'下载'}else{'缓存'})" }
    }
}
Write-Host 'DONE'