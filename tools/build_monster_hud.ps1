# 生成怪物 HUD 数据：
#   Data\monster_hud.json  怪物 GameID / em 编号 / 中文名 / 可捕捉阈值% / 属性弱点星级
#   Data\monster_icons.zip 怪物头像 png（按 em 编号命名）
#   Data\hud_maps\*.map    各游戏版本的怪物内存偏移表
# 数据来源：HunterPie（MonsterData.xml + Languages\zh-cn.xml + MonsterHunter.Resources Icons + address\*.map）
param(
    [string]$HunterPieDir = 'C:\Users\Master\xwechat_files\wxid_4f2mrn6sv4k022_59d6\msg\file\2026-12\MHWpai'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$dataDir = Join-Path $root 'src\MhwSave.Core\Data'

$xml = [xml](Get-Content (Join-Path $HunterPieDir 'HunterPie.Resources\Data\MonsterData.xml') -Raw -Encoding utf8)
$lang = [xml](Get-Content (Join-Path $HunterPieDir 'Languages\zh-cn.xml') -Raw -Encoding utf8)
$names = @{}
foreach ($m in $lang.Strings.Monsters.Monster) {
    $names[$m.ID] = $m.Name
}
$partNames = @{}
foreach ($p in @($lang.Strings.Parts.Part)) {
    if ($null -ne $p) { $partNames[[string]$p.ID] = [string]$p.Name }
}
# HunterPie 自带简中语言包把部分特殊机制/状态名机翻了（如 Removable Charge→“可消除的命令”、
# Big Flinch→“大胆怯”）；这些不是官方简体译名。
# 同一名称 ID 在不同怪物身上对应不同机制（如 CHARGE 在雷狼龙/狱狼龙、REMOVABLE_HORNS 在
# 金狮子/绚辉龙），所以必须按 em + 名称 ID 逐怪校正，不能按 ID 全局替换。
# 校正用词已逐项对照本地百科库 monsters.json 与 mhdatalab.com 怪物详情（mhdatalab 用词优先）。
# HUD 显示分类：part = 实体部位；mechanic = 怪物机制状态；buildup = 特殊积蓄。
# 其余未列出的可拆部位（尾巴/头/角等实体）都按 part 处理。
$partKindById = @{
    'MONSTER_PART_CHARGE'              = 'mechanic'
    'MONSTER_PART_RAGE'                = 'mechanic'
    'MONSTER_PART_KNOCKDOWN'           = 'mechanic'
    'MONSTER_PART_REPEL'               = 'mechanic'
    'MONSTER_PART_BIG_FLINCH'          = 'buildup'
    'MONSTER_PART_COUNTERATTACK'       = 'buildup'
    'MONSTER_PART_SKY_FALL'            = 'buildup'
    'MONSTER_PART_EMERGE_SNOW_HEAD'    = 'buildup'
    'MONSTER_PART_EMERGE_SNOW_BODY'    = 'buildup'
    'MONSTER_PART_EMERGE_SNOW_TAIL'    = 'buildup'
}
$partNameOverridesByEm = @{
    'em001_02|MONSTER_PART_BIG_FLINCH'        = '劫炎炸膛值'
    'em002_02|MONSTER_PART_BIG_FLINCH'        = '劫炎炸膛值'
    'em043_00|MONSTER_PART_BIG_FLINCH'        = '特殊反击硬直'
    'em043_05|MONSTER_PART_BIG_FLINCH'        = '特殊反击硬直'
    'em043_05|MONSTER_PART_COUNTERATTACK'     = '反击积蓄'
    'em057_00|MONSTER_PART_CHARGE'            = '解除带电炸膛'
    'em057_01|MONSTER_PART_CHARGE'            = '解除龙光状态'
    'em023_00|MONSTER_PART_RAGE'              = '解除斗气硬化'
    'em023_05|MONSTER_PART_RAGE'              = '解除斗气硬化'
    'em023_00|MONSTER_PART_REMOVABLE_HORNS'   = '破坏单角'
    'em023_05|MONSTER_PART_REMOVABLE_HORNS'   = '破坏单角'
    'em023_00|MONSTER_PART_REMOVABLE_HORNS_2' = '破坏双角'
    'em023_05|MONSTER_PART_REMOVABLE_HORNS_2' = '破坏双角'
    'em117_00|MONSTER_PART_REMOVABLE_HORNS'   = '角'
    'em117_00|MONSTER_PART_REMOVABLE_HORNS_2' = '大角的黄金'
    'em113_00|MONSTER_PART_COUNTERATTACK'     = '反击硬直'
    'em113_01|MONSTER_PART_COUNTERATTACK'     = '反击硬直'
    'em013_00|MONSTER_PART_KNOCKDOWN'         = '器械硬直'
    'em106_00|MONSTER_PART_REPEL'             = '击退值'
    'em111_05|MONSTER_PART_SKY_FALL'          = '坠机积蓄'
    'em124_00|MONSTER_PART_SKY_FALL'          = '坠机积蓄'
    'em122_00|MONSTER_PART_EMERGE_SNOW_HEAD'  = '出雪积蓄（头部）'
    'em122_00|MONSTER_PART_EMERGE_SNOW_BODY'  = '出雪积蓄（身体）'
    'em122_00|MONSTER_PART_EMERGE_SNOW_TAIL'  = '出雪积蓄（尾巴）'
}
# HunterPie 的 zh-cn 语言包部分怪物名沿用了繁体/旧译名；
# 统一以项目内百科（官方简体中文）的怪物名为准，避免 HUD 与百科叫法不一致。
$officialNames = @{}
$monsterJson = Join-Path $dataDir 'monsters.json'
if (Test-Path $monsterJson) {
    foreach ($mm in (Get-Content $monsterJson -Raw -Encoding utf8 | ConvertFrom-Json)) {
        if ($null -ne $mm.id -and $mm.name) { $officialNames[[int]$mm.id] = [string]$mm.name }
    }
}
$elems = @{
    ELEMENT_FIRE = 'fire'; ELEMENT_WATER = 'water'; ELEMENT_THUNDER = 'thunder';
    ELEMENT_ICE = 'ice'; ELEMENT_DRAGON = 'dragon'
}
$list = [System.Collections.Generic.List[object]]::new()
foreach ($m in $xml.Monsters.Monster) {
    $em = [string]$m.ID
    if ($em.StartsWith('ems')) { continue }
    $name = $names[$em]
    if (-not $name) { $name = $em }
    $gameId = [int]$m.GameID
    if ($officialNames.ContainsKey($gameId)) { $name = $officialNames[$gameId] }
    $weak = [ordered]@{ fire = 0; water = 0; thunder = 0; ice = 0; dragon = 0 }
    foreach ($w in @($m.Weaknesses.Weakness)) {
        if ($null -eq $w) { continue }
        $key = $elems[[string]$w.ID]
        if ($key) { $weak[$key] = [int]$w.Stars }
    }
    $parts = [System.Collections.Generic.List[object]]::new()
    $removableIdx = 0
    foreach ($p in @($m.Parts.Part)) {
        if ($null -eq $p) { continue }
        $nameKey = [string]$p.Name
        $partName = if ($partNames.ContainsKey($nameKey)) { $partNames[$nameKey] } else { $nameKey }
        $overrideKey = "${em}|$nameKey"
        if ($partNameOverridesByEm.ContainsKey($overrideKey)) { $partName = $partNameOverridesByEm[$overrideKey] }
        $isRemovable = ([string]$p.IsRemovable -eq 'true')
        $partKind = if ($partKindById.ContainsKey($nameKey)) { $partKindById[$nameKey] } else { 'part' }
        $idxAttr = [string]$p.Index
        $index = if ($idxAttr.Length -gt 0) { [int]$idxAttr } else { $removableIdx }
        if ($isRemovable) { $removableIdx++ }
        $thresholds = [System.Collections.Generic.List[int]]::new()
        foreach ($b in @($p.Break)) {
            if ($null -ne $b -and $null -ne $b.Threshold) { $thresholds.Add([int]$b.Threshold) }
        }
        $parts.Add([ordered]@{
            name = $partName
            kind = $partKind
            group = if ($p.Group) { [string]$p.Group } else { 'MISC' }
            removable = $isRemovable
            skip = ([string]$p.Skip -eq 'true')
            index = $index
            thresholds = @($thresholds)
        })
    }
    # HunterPie 同时给出普通部位和可拆部位（如“头部”+“可破坏的头部”、“尾巴”+“可断的尾巴”）。
    # 两套条目指向同一实体部位，平铺展示会重名；把可拆部位的破坏阈值合并进同名普通部位后移除重复项。
    $normalNames = [System.Collections.Generic.HashSet[string]]::new()
    foreach ($p in $parts) {
        if (-not $p.removable) { [void]$normalNames.Add([string]$p.name) }
    }
    $dupeRemovable = [System.Collections.Generic.List[object]]::new()
    foreach ($p in $parts) {
        if (-not $p.removable) { continue }
        $normName = ([string]$p.name) -replace '^(可破坏的|可断的|可消除的)', ''
        if (-not $normalNames.Contains($normName)) { continue }
        foreach ($target in $parts) {
            if (-not $target.removable -and [string]$target.name -eq $normName) {
                $merged = @($target.thresholds) + @($p.thresholds) | Select-Object -Unique | Sort-Object
                $target['thresholds'] = @($merged)
                break
            }
        }
        $dupeRemovable.Add($p)
    }
    foreach ($p in $dupeRemovable) { $parts.Remove($p) | Out-Null }
    $list.Add([ordered]@{
        em = $em
        gameId = $gameId
        name = $name
        capture = [double]::Parse($m.Capture, [Globalization.CultureInfo]::InvariantCulture)
        parts = @($parts)
        weaknesses = $weak
    })
}
$list = @($list | Sort-Object { $_.gameId })
$json = ConvertTo-Json -InputObject ([ordered]@{ version = 1; monsters = $list }) -Depth 6
[System.IO.File]::WriteAllText((Join-Path $dataDir 'monster_hud.json'), $json, [System.Text.UTF8Encoding]::new($false))
"monster_hud.json: $($list.Count) monsters"

# 头像 zip（条目名 = emXXX_YY.png）
$iconSrc = Join-Path $HunterPieDir 'HunterPie.Resources\Monsters\Icons'
$zipPath = Join-Path $dataDir 'monster_icons.zip'
Remove-Item $zipPath -ErrorAction SilentlyContinue
$zip = [System.IO.Compression.ZipFile]::Open($zipPath, 'Create')
$iconCount = 0
try {
    foreach ($f in Get-ChildItem $iconSrc -Filter *.png) {
        if ($names.ContainsKey($f.BaseName) -or $list.em -contains $f.BaseName) {
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, $f.Name) | Out-Null
            $iconCount++
        }
    }
} finally { $zip.Dispose() }
"monster_icons.zip: $iconCount icons, $((Get-Item $zipPath).Length) bytes"

# 版本 map
$mapSrc = Join-Path $HunterPieDir 'address'
$mapDst = Join-Path $dataDir 'hud_maps'
New-Item -ItemType Directory -Force -Path $mapDst | Out-Null
Get-ChildItem $mapDst -Filter *.map -ErrorAction SilentlyContinue | Remove-Item -Force
$mapCount = 0
foreach ($f in Get-ChildItem $mapSrc -Filter 'MonsterHunterWorld.*.map') {
    Copy-Item $f.FullName (Join-Path $mapDst $f.Name) -Force
    $mapCount++
}
"hud_maps: $mapCount maps"