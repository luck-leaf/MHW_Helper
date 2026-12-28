# 由 mhw-db 的套装数据生成 setbonus.json（套装技能表）
# 输入：_cache/mhwdb/armorsets.json（英文，含 bonus.ranks）
#       src/MhwSave.Core/Data/armors.json（中文套装名 + slug）
#       src/MhwSave.Core/Data/skills.json（套装技能中文名，series=1）
# 输出：src/MhwSave.Core/Data/setbonus.json
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$data = Join-Path $root 'src\MhwSave.Core\Data'

$armors = Get-Content (Join-Path $data 'armors.json') -Raw | ConvertFrom-Json
$skills = Get-Content (Join-Path $data 'skills.json') -Raw | ConvertFrom-Json
$sets = Get-Content (Join-Path $root '_cache\mhwdb\armorsets.json') -Raw | ConvertFrom-Json

$mhw = @{}
foreach ($s in $sets) { $mhw[$s.name] = $s }
$skillBySlug = @{}
foreach ($s in $skills) { $skillBySlug[$s.slug] = $s }

# 我方 slug 的 α/β/γ 与 M 位「+」后缀 → mhw-db 命名
function Convert-Slug([string]$x) {
    $t = $x -replace ' α\+$', ' Alpha +' -replace ' β\+$', ' Beta +' -replace ' γ\+$', ' Gamma +'
    $t = $t -replace ' α$', ' Alpha' -replace ' β$', ' Beta' -replace ' γ$', ' Gamma'
    return ($t -replace '\s+', ' ')
}

$bonuses = [ordered]@{}
$setRows = @()
foreach ($a in $armors) {
    $key = Convert-Slug $a.slug
    if (-not $mhw.ContainsKey($key)) { continue }
    $m = $mhw[$key]
    if (-not $m.bonus) { continue }

    $bs = $m.bonus.name
    if (-not $bonuses.Contains($bs)) {
        $sk = $skillBySlug[$bs]
        $ranks = @()
        $i = 0
        foreach ($r in $m.bonus.ranks) {
            $i++
            $ranks += [ordered]@{
                pieces = [int]$r.pieces
                level  = $i   # 档位序号即技能等级（mhw-db 各档 skill.level 恒为 1）
                effect = [string]$r.description
            }
        }
        $bonuses[$bs] = [ordered]@{
            slug     = $bs
            name     = if ($sk) { $sk.name } else { $bs }
            maxLevel = if ($sk) { [int]$sk.maxLevel } else { $ranks.Count }
            desc     = if ($sk) { $sk.desc } else { '' }
            ranks    = $ranks
        }
    }
    $setRows += [ordered]@{
        setId  = [int]$a.id
        name   = $a.name
        slug   = $a.slug
        rarity = [int]$a.rarity
        bonus  = $bs
    }
}

$out = [ordered]@{
    source  = 'mhw-db.com/armor/sets 的 bonus 字段，与 poedb 套装/技能中文名按 slug 对齐'
    bonuses = @($bonuses.Values)
    sets    = $setRows
}
$json = $out | ConvertTo-Json -Depth 10
[IO.File]::WriteAllText((Join-Path $data 'setbonus.json'), $json, [Text.UTF8Encoding]::new($false))

"套装技能: $($bonuses.Count) 个"
"带套装技能的套装: $($setRows.Count) 套"
"文件大小: $((Get-Item (Join-Path $data 'setbonus.json')).Length) B"
