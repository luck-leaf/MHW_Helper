$ErrorActionPreference = 'Stop'
Set-Location 'E:\Project\MHW_Helper'
$f = Get-Content _cache\weapons_full.json -Raw | ConvertFrom-Json
"weapons_full = $($f.Count)"
"--- mode 分布 ---"
$f | Group-Object mode | ForEach-Object { "  '$($_.Name)' : $($_.Count)" }
"--- mat 条数分布 ---"
$f | Group-Object { $_.mats.Count } | Sort-Object { [int]$_.Name } | ForEach-Object { "  mats=$($_.Name) : $($_.Count)" }
"--- mats>30 的样本 ---"
$big = $f | Where-Object { $_.mats.Count -gt 30 }
"  数量 $($big.Count)"
$big | Select-Object -First 3 | ForEach-Object {
    "  $($_.slug) mode=$($_.mode) mats=$($_.mats.Count) pred='$($_.pred)'"
}
"--- 黑龙铳枪 ---"
$f | Where-Object { $_.slug -like 'Blackwing*' } | Select-Object -First 5 | ForEach-Object { "  $($_.slug) mode=$($_.mode) mats=$($_.mats.Count) pred=$($_.pred) unlock=$($_.unlock)" }
