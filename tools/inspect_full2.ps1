$ErrorActionPreference = 'Stop'
Set-Location 'E:\Project\MHW_Helper'
$f = Get-Content _cache\weapons_full.json -Raw | ConvertFrom-Json
"条目 $($f.Count)"
"--- mats 条数 ---"
$f | Group-Object { $_.mats.Count } | Sort-Object { [int]$_.Name } | ForEach-Object { "  mats=$($_.Name) : $($_.Count)" }
"--- 解锁条件样本 ---"
$f | Where-Object { $_.unlock } | Select-Object -First 5 | ForEach-Object { "  $($_.slug) -> $($_.unlock)" }
"--- 抽查 ---"
foreach ($s in @('Buster Sword I', 'Chrome Deathscythe III', 'Ogre''s Jaw III', 'Blackwing Gunlance I')) {
    $x = $f | Where-Object { $_.slug -eq $s }
    if ($x) {
        "  $s : mode=$($x.mode) cost=$($x.cost) pred='$($x.pred)' unlock='$($x.unlock)'"
        $x.mats | ForEach-Object { "      - $($_.name) x$($_.qty)$(if($_.needUnlock){' [需解锁]'})" }
    }
}
"--- 材料数最多的前 5 ---"
$f | Sort-Object { $_.mats.Count } -Descending | Select-Object -First 5 | ForEach-Object { "  $($_.slug) : $($_.mats.Count)" }
