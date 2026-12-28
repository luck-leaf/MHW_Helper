$ErrorActionPreference = 'Stop'
Set-Location 'E:\Project\MHW_Helper'

function Norm([string]$s) {
    if (-not $s) { return '' }
    $t = $s.ToLowerInvariant()
    $t = $t -replace "[\s\.\-_'’·:]", ''
    $t = $t -replace 'xii$', '12' -replace 'viii$', '8' -replace 'vii$', '7' -replace 'iii$', '3'
    $t = $t -replace 'ii$', '2' -replace 'iv$', '4' -replace 'vi$', '6' -replace 'ix$', '9'
    $t = $t -replace 'xi$', '11' -replace 'x$', '10' -replace 'v$', '5' -replace 'i$', '1'
    return $t
}

$pw = Get-Content src\MhwSave.Core\Data\weapons.json -Raw | ConvertFrom-Json
$mw = Get-Content _cache\mhwdb\weapons.json -Raw | ConvertFrom-Json

$map = @{}
foreach ($x in $mw) {
    $k = Norm $x.name
    if (-not $map.ContainsKey($k)) { $map[$k] = $x }
}
"mhw-db 条目 $($mw.Count) / 唯一键 $($map.Count)"

$hit = 0; $miss = 0; $withCraft = 0; $withUpg = 0
$missSamples = New-Object System.Collections.Generic.List[string]
foreach ($p in $pw) {
    $k = Norm $p.slug
    if ($map.ContainsKey($k)) {
        $hit++
        $c = $map[$k].crafting
        if ($c.craftingMaterials.Count -gt 0) { $withCraft++ }
        if ($c.upgradeMaterials.Count -gt 0) { $withUpg++ }
    }
    else {
        $miss++
        if ($missSamples.Count -lt 12) { $missSamples.Add($p.slug) }
    }
}
"命中 $hit / 未命中 $miss"
"命中里 mhw-db 有制作材料: $withCraft / 有强化材料: $withUpg"
"未命中样本:"
$missSamples | ForEach-Object { "  $_" }
