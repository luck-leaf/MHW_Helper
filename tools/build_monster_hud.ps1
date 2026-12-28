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
$names = @{}
foreach ($m in ([xml](Get-Content (Join-Path $HunterPieDir 'Languages\zh-cn.xml') -Raw -Encoding utf8)).Strings.Monsters.Monster) {
    $names[$m.ID] = $m.Name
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
    $list.Add([ordered]@{
        em = $em
        gameId = $gameId
        name = $name
        capture = [double]::Parse($m.Capture, [Globalization.CultureInfo]::InvariantCulture)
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