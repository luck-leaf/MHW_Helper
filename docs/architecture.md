# 架构设计

## 1. 总体结构

项目采用「核心逻辑 / 桌面界面 / 命令行诊断」三层结构，解决方案文件为 `MhwSave.slnx`。

```text
src/
├─ MhwSave.Core/     # 与界面无关的核心逻辑、数据模型和内嵌资源
├─ MhwSave.App/      # WPF 桌面程序
└─ MhwSave.Cli/      # 命令行诊断工具
tools/               # 数据抓取、映射生成、图标构建等辅助工程
```

### MhwSave.Core

`MhwSave.Core` 是纯 .NET 库，不引用 WPF，负责：

- 存档读取与解密：`SaveCrypto`、`MhwSaveFile`、`CharacterSlot`、`ItemBox`
- 数据目录与索引：`MhwDatabase`、`ItemCatalog`、`DecorationCatalog`、`MonsterHudCatalog`
- 配装求解：`Loadout/LoadoutSolver`、`LoadoutModels`、`WeaponTrees`、`CraftableFilter`
- 怪物 HUD 数据读取：`Hud/MhwGameReader`、`GameMemoryMap`
- 内嵌资源：数据库 JSON、图标包、怪物头像包、HUD 偏移表

游戏数据通过 `EmbeddedResource` 编译进程序集，运行时无需联网或读取外部数据文件。

### MhwSave.App

WPF 桌面程序，按页面拆分 ViewModel：

- `SaveViewModel`：导航、角色与存档状态、当前页面切换
- `LoadoutViewModel`：配装目标、配置保存、方案求解与结果展示
- `DetailViewModel`：百科条目与详情抽屉
- `MonsterHudViewModel`：怪物 HUD 实时轮询与悬浮窗状态

主要界面组件：

- `MainWindow.xaml`：主窗口、左侧导航、配装页、百科页、珠子库存、HUD 页
- `HudOverlayWindow.xaml`：挂在游戏窗口上的透明悬浮窗
- `IconProvider`：从内嵌 zip 懒加载并缓存物品 / 装备 / 怪物图标
- `GridViewAutoLayout`、`GridViewSort`、`SmoothScroll`、`ResponsiveColumnsPanel`：表格自适应列宽、排序、滚轮缓动和响应式布局

### MhwSave.Cli

命令行工具用于离线验证和排查问题，提供：

- 存档解析结果查看
- `loadout` 配装求解验证
- `hud` 游戏内存读取验证
- `trees` 武器衍生树查看
- `item` / `coverage` 等数据排查子命令

## 2. 数据流

### 存档数据流

```text
SAVEDATA1000（只读）
  → SaveCrypto 解密
  → MhwSaveFile / CharacterSlot / ItemBox
  → SaveViewModel
  → 存档页、珠子库存、配装计算
```

存档只在读取阶段打开，程序不会写回或修改原文件。切换角色后，配装、珠子库存和后续计算都跟随当前显式选中的角色状态。

### 配装计算数据流

```text
用户目标与限制（技能目标 / 武器 / 护石 / 排除项）
  → 存档进度与可制作装备过滤（CraftableFilter / UnlockMap）
  → 候选装备池与待选珠子池
  → 装备组合搜索
  → 珠子插入与技能缺口分配
  → 护石补位 / 校验
  → 结果排序与技能来源拆分
  → 结果卡展示、保存方案
```

求解器不设置固定时间上限，通过剪枝和候选约束控制搜索规模，在界面中通过 loading 状态和实时进度反馈求解过程。

### 怪物 HUD 数据流

```text
MonsterHunterWorld 进程
  → 按游戏 build 选择 hud_maps/*.map 偏移表
  → MhwGameReader.Poll() 只读三槽怪物数据
  → MonsterHudViewModel（约 300ms 轮询）
  → HUD 页面 / HudOverlayWindow 悬浮窗
```

HUD 只调用 `ReadProcessMemory` 读取内存，不向游戏进程写入数据。悬浮窗锁定状态启用鼠标穿透，不抢占游戏焦点；进入调整状态后接收鼠标事件用于拖动和缩放。

## 3. 本地存储

程序目录下的以下文件属于每台机器 / 每个用户的本地状态，不纳入版本库：

| 文件 | 用途 |
|---|---|
| `loadouts.json` | 配装配置（要求）与已保存方案 |
| `settings.json` | 程序设置（详细日志开关等） |
| `hud_overlay.json` | 怪物 HUD 悬浮窗的屏幕位置与大小 |
| `logs/` | 详细日志输出目录 |

配置采用程序目录落盘，便于便携版整体拷贝和迁移。

## 4. 数据与资源生成

`tools/` 目录保存数据生成与校验工具，产物写入 `src/MhwSave.Core/Data/`：

- 基础数据库：`tools/DataMiner` 等解析外部数据源并生成 JSON
- 解锁映射：`tools/UnlockMapGen` 根据存档与加工屋数据生成 `unlockmap.json`
- 技能上限与防具说明：`tools/SkillCapGen`、`tools/ArmorMetaGen`
- 图标资源：PowerShell 脚本抓取并构建 `icons.zip`、`iconmap.json`
- 怪物 HUD：`tools/build_monster_hud.ps1` 生成怪物资料、头像与版本偏移表

这些工具属于开发期辅助流程，普通运行和发布不依赖外部网络。