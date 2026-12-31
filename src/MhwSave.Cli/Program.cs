using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MhwSave.Core;
using MhwSave.Core.Loadout;
using MhwSave.Core.Hud;

Console.OutputEncoding = Encoding.UTF8;

string path = args.Length > 0 && !args[0].StartsWith("loadout")
    ? args[0]
    : @"D:\steam\userdata\912486813\582010\remote\SAVEDATA1000";

if (args.Length > 0 && args[0] == "loadout")
    return RunLoadout(args.Skip(1).ToArray());

// 排查用：读一次游戏内存，打印当前地图内大型怪物（HUD 页面的数据源）
if (args.Length > 0 && args[0] == "hud")
    return RunHud(args.Skip(1).ToArray());

if (args.Length > 0 && args[0] == "item")
    return RunItem(args.Skip(1).ToArray());

if (args.Length > 0 && args[0] == "coverage")
    return RunCoverage();

// 排查用：打印某类武器的衍生树（二级下拉 + 三级下拉的实际文字）
if (args.Length > 0 && args[0] == "trees")
    return RunTrees(args.Skip(1).ToArray());

if (!File.Exists(path))
{
    Console.WriteLine($"文件不存在: {path}");
    return 1;
}

try
{
    var save = MhwSaveFile.Load(path);
    Console.WriteLine("========== 头部 ==========");
    Console.WriteLine(save.DescribeHeader());
    Console.WriteLine("========== 角色槽 ==========");
    Console.WriteLine(save.DescribeSlots());
    Console.WriteLine("========== 区间 ==========");
    Console.WriteLine(save.DescribeRegions());
    return 0;
}
catch (Exception ex)
{
    Console.WriteLine("解析失败: " + ex);
    return 2;
}

// ═══════════════════════════════════════════════════════════
//  loadout 子命令：离线验证配装求解器
//  用法：loadout <存档路径> --skills "攻击:7,看破:7" [--weapon 名]
//         [--charm 名] [--any-deco] [--max 5] [--slot 0] [--mode gear|deco]
//         [--exclude "回避性能,昏厥耐性"] [--verbose]
// ═══════════════════════════════════════════════════════════
static int RunLoadout(string[] a)
{
    string savePath = @"D:\steam\userdata\912486813\582010\remote\SAVEDATA1000";
    string skills = "";
    string? weapon = null, charm = null;
    bool anyDeco = false;
    int max = 5, slotIndex = -1;
    int rarity = 12, minRarity = 0;
    bool unlocked = false;
    bool verbose = false;
    var mode = LoadoutMode.GearFirst;
    string exclude = "";
    string excludePieces = "";
    int budget = 5000;                  // 毫秒；0 = 不限（一路穷举求最优）

    for (int i = 0; i < a.Length; i++)
    {
        switch (a[i])
        {
            case "--skills": skills = a[++i]; break;
            case "--weapon": weapon = a[++i]; break;
            case "--charm": charm = a[++i]; break;
            case "--exclude": exclude = a[++i]; break;
            case "--exclude-piece": excludePieces = a[++i]; break;
            case "--any-deco": anyDeco = true; break;
            case "--budget": budget = int.Parse(a[++i]); break;
            case "--max": max = int.Parse(a[++i]); break;
            case "--slot": slotIndex = int.Parse(a[++i]); break;
            case "--rarity": rarity = int.Parse(a[++i]); break;
            case "--minrarity": minRarity = int.Parse(a[++i]); break;
            case "--unlocked": unlocked = true; break;
            case "--mode":
                mode = a[++i].StartsWith("deco", StringComparison.OrdinalIgnoreCase)
                    ? LoadoutMode.DecoFirst : LoadoutMode.GearFirst;
                break;
            case "--verbose": verbose = true; break;
            default: savePath = a[i]; break;
        }
    }

    if (!File.Exists(savePath))
    {
        Console.WriteLine($"存档不存在: {savePath}");
        return 1;
    }

    // 书写顺序 = 优先级：写在前面的技能先满足
    // 技能名后面可以跟档位记号：! = 必须达成、~ = 添头、不加 = 尽量达成（与界面一致）
    var goals = skills.Split(new[] { ',', '，', ';' }, StringSplitOptions.RemoveEmptyEntries)
        .Select(t =>
        {
            t = t.Trim();
            var tier = GoalTier.Want;
            if (t.EndsWith("!")) { tier = GoalTier.Must; t = t[..^1].Trim(); }
            else if (t.EndsWith("~")) { tier = GoalTier.Bonus; t = t[..^1].Trim(); }
            var parts = t.Split(new[] { ':', '：' }, StringSplitOptions.RemoveEmptyEntries);
            return (parts, tier);
        })
        .Where(x => x.parts.Length == 2)
        .Select((x, i) => new SkillGoal(x.parts[0].Trim(), int.TryParse(x.parts[1], out int lv) ? lv : 1, i, x.tier))
        .ToList();

    if (goals.Count == 0)
    {
        Console.WriteLine("请用 --skills \"攻击:7,看破:7\" 指定目标技能");
        return 1;
    }

    var save = MhwSaveFile.Load(savePath);
    var slot = slotIndex >= 0
        ? save.Slots.FirstOrDefault(s => s.SlotNumber == slotIndex)
        : save.Slots.Where(s => !s.IsEmpty).OrderByDescending(s => s.PlaytimeSeconds).FirstOrDefault();

    if (slot == null || slot.IsEmpty)
    {
        Console.WriteLine("没有可用角色槽");
        return 1;
    }

    var stock = slot.Box.Decorations
        .GroupBy(d => (int)d.ItemId)
        .ToDictionary(g => g.Key, g => (int)g.Sum(x => x.Quantity));

    Console.WriteLine($"角色：{slot.DisplayName}  HR{slot.HunterRank}/MR{slot.MasterRank}");
    Console.WriteLine($"珠子库存：{stock.Count} 种 / {stock.Values.Sum()} 颗");
    Console.WriteLine($"约束：{(anyDeco ? "珠子不限" : "只用库存珠子")} · 防具 {(unlocked ? "按存档解锁（位图）" : $"≤R{rarity}")} · 武器 {(weapon ?? "未指定")} · 护石 {(charm ?? "自动")} · 取向 {(mode == LoadoutMode.DecoFirst ? "珠子优先" : "装备优先")}");
    if (exclude.Trim().Length > 0)
        Console.WriteLine($"排除词条：{string.Join("、", exclude.Split(new[] { ',', '，', '、' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()))}");
    Console.WriteLine();

    var report = LoadoutSolver.Solve(goals, new LoadoutOptions
    {
        Mode = mode,
        ExcludedSkills = exclude.Split(new[] { ',', '，', '、', ';', '；' },
                                       StringSplitOptions.RemoveEmptyEntries)
                                .Select(x => x.Trim())
                                .Where(x => x.Length > 0)
                                .ToHashSet(StringComparer.Ordinal),
        ExcludedPieces = excludePieces.Split(new[] { ',', '，', '、', ';', '；' },
                                             StringSplitOptions.RemoveEmptyEntries)
                                      .Select(x => x.Trim())
                                      .Where(x => x.Length > 0)
                                      .ToHashSet(StringComparer.Ordinal),
        WeaponName = weapon,
        CharmName = charm,
        UseOnlyOwnedDecorations = !anyDeco,
        DecorationStock = stock,
        MaxResults = max,
        TimeBudgetMs = budget,
        MaxArmorRarity = unlocked ? 12 : rarity,
        MinArmorRarity = minRarity,
        MaxCharmRarity = rarity,
        CraftableArmor = unlocked ? UnlockedGear.From(slot).ArmorNames : null,
    });

    // 求解器会把目标去重、按优先级排序、裁到上限，这里用它的归一化结果，别用命令行原始输入
    var aims = report.Goals.Count > 0 ? report.Goals : goals.OrderBy(g => g.Priority).ToList();
    Console.WriteLine($"目标（按优先级）：{string.Join("  >  ", aims.Select(g => $"{g.Skill} Lv{g.Level}"))}");
    Console.WriteLine();
    Console.WriteLine($"耗时 {report.ElapsedMs} ms · 探索 {report.ExploredNodes:N0} 节点" +
                      (report.TimedOut ? " · 已超时截断" : "") + $" · {report.Note}");
    Console.WriteLine(new string('─', 78));

    int rank = 1;
    foreach (var r in report.Results)
    {
        Console.WriteLine($"[{rank++}] {(string.IsNullOrEmpty(r.AltTag) ? "" : $"[{r.AltTag}] ")}{r.Headline}  (槽位浪费 {r.SlotWaste})");
        Console.WriteLine($"     武器：{r.WeaponName}   护石：{r.CharmName}");
        foreach (var p in r.Pieces)
            Console.WriteLine($"     {p.PartCn}  {p.Name,-20} 槽 {p.SlotText,-8} {p.SkillText}");
        Console.WriteLine($"     技能：{r.SkillLine}");
        if (r.SetBonusHits.Count > 0)
            Console.WriteLine("     套装：" + string.Join("  ", r.SetBonusHits.Select(b => b.Text)));
        if (r.Decorations.Count > 0)
            Console.WriteLine("     珠子：" + string.Join("  ", r.Decorations.Select(d => $"{d.HostName}【{d.SlotLevel}】{d.DecoName}({d.GainText})")));
        else
            Console.WriteLine("     珠子：无");
        Console.WriteLine($"     孔位：{r.SlotText}   {r.EmptySlotText}");
        Console.WriteLine($"     来源：{r.SourceLine}");
        Console.WriteLine();
    }

    if (verbose)
    {
        var db = MhwDatabase.Current;
        Console.WriteLine($"数据库：防具件 {db.AllArmorPieces.Count} · 武器 {db.Weapons.Count} · 护石 {db.Charms.Count} · 珠子 {db.Decorations.Count}");
    }

    return report.HasResults ? 0 : 3;
}

// ═══════════════════════════════════════════════════════════
//  item 子命令：离线验证素材库（kiranico 数据）与详情投影
//  用法：item 燕雀石 大地结晶
// ═══════════════════════════════════════════════════════════
static int RunItem(string[] names)
{
    var db = MhwDatabase.Current;
    Console.WriteLine($"素材库：{db.Items.Count} 条 · 名称索引 {db.ItemByName.Count} 条");

    if (names.Length == 0)
    {
        foreach (var top in db.Items.OrderByDescending(i => i.Uses.Count).Take(10))
            Console.WriteLine($"  {top.Name,-14} {top.RarityText,-4} 获取 {top.Drops.Count,-3} 用途 {top.Uses.Count}");
        return 0;
    }

    int miss = 0;
    foreach (var name in names)
    {
        var it = db.FindItem(name);
        if (it == null)
        {
            Console.WriteLine($"[未找到] {name}");
            miss++;
            continue;
        }

        Console.WriteLine();
        Console.WriteLine($"══ {it.Name} ══ {it.RarityText} · 最大 {it.MaxText} · 买 {it.BuyText} · 卖 {it.SellText}");
        Console.WriteLine($"   {it.Desc}");
        Console.WriteLine($"   获取：采集 {it.GatherCount} · 怪物 {it.MonsterCount} · 任务 {it.QuestCount} · 随从 {it.TailCount}");
        foreach (var g in it.GatherGroups.Take(3))
            Console.WriteLine($"     [采集] {g.Title} {g.ModeText} {g.RateText}");
        foreach (var g in it.MonsterGroups.Take(3))
            Console.WriteLine($"     [怪物] {g.Title} {g.RateText}");
        foreach (var g in it.QuestGroups.Take(3))
            Console.WriteLine($"     [任务] {g.Name} {g.RateText}");
        Console.WriteLine($"   用途：武器 {it.WeaponUseCount} · 防具 {it.ArmorUseCount} · 护石 {it.CharmUseCount}");
        Console.WriteLine($"     武器：{string.Join("、", it.WeaponUses.Take(4).Select(u => $"{u.Name}×{u.Count}"))}");
        Console.WriteLine($"     防具：{string.Join("、", it.ArmorUses.Take(4).Select(u => $"{u.Name}×{u.Count}"))}");
    }

    return miss == 0 ? 0 : 3;
}

// 统计「装备制作材料名 → 素材库」的命中率，衡量详情面板互链覆盖度
static int RunCoverage()
{
    var db = MhwDatabase.Current;
    Console.WriteLine($"素材库 {db.Items.Count} 条；装备 {db.Weapons.Count} 武器 / {db.AllArmorPieces.Count} 防具 / {db.Charms.Count} 护石");

    var seen = new Dictionary<string, int>();
    int total = 0, hit = 0;

    void Probe(IEnumerable<string> names)
    {
        foreach (var n in names)
        {
            if (string.IsNullOrWhiteSpace(n)) continue;
            total++;
            if (db.FindItem(n) != null) { hit++; continue; }
            seen[n] = seen.TryGetValue(n, out int c) ? c + 1 : 1;
        }
    }

    foreach (var w in db.Weapons) Probe(w.Materials.Select(m => m.Name));
    foreach (var p in db.AllArmorPieces) Probe(p.Materials.Select(m => m.Name));
    foreach (var c in db.Charms) Probe(c.Materials.Select(m => m.Name));

    Console.WriteLine($"材料条目 {total} 次 · 命中 {hit} 次 · 命中率 {(total == 0 ? 0 : hit * 100.0 / total):F1}%");
    Console.WriteLine($"未命中去重 {seen.Count} 种，出现最多的 20 种：");
    foreach (var kv in seen.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).Take(20))
        Console.WriteLine($"  {kv.Key,-18} ×{kv.Value}");
    return 0;
}

/// <summary>
/// 排查用：打印衍生树。参数是武器类型（如「弓」）与可选的树名关键字；
/// 不带参数就只列每条线的下拉文字。
/// </summary>
static int RunTrees(string[] a)
{
    var db = MhwDatabase.Current;
    var index = WeaponTrees.Build(db.Weapons);

    string? type = a.Length > 0 ? a[0] : null;
    string? keyword = a.Length > 1 ? a[1] : null;
    bool detail = a.Length > 2 && a[2] == "-v";

    Console.WriteLine($"衍生树 {index.Trees.Count} 棵 · 类型 {string.Join(" / ", index.Types)}");
    foreach (var t in index.OfType(type))
    {
        if (keyword != null && !t.Name.Contains(keyword, StringComparison.Ordinal)) continue;
        Console.WriteLine($"[{t.TypeCn}] {t.Display}   （根 {string.Join(" / ", t.RootNames)}）");
        if (detail)
        {
            foreach (var s in t.Stages)
                Console.WriteLine($"      {s.Label}");
        }
    }
    return 0;
}

/// <summary>
/// 排查用：读一次 MonsterHunterWorld 进程，打印当前地图内大型怪物的血量 / 可捕捉 / 目标状态。
/// 用法：hud [--count N]（默认读 1 次，N 次间隔 500ms）
/// </summary>
static int RunHud(string[] a)
{
    int count = 1;
    for (int i = 0; i < a.Length; i++)
    {
        if (a[i] == "--count" && i + 1 < a.Length) count = int.Parse(a[++i]);
    }

    Console.WriteLine($"怪物目录 {MonsterHudCatalog.All.Count} 只 · 偏移表版本 {string.Join(", ", GameMemoryMaps.Versions)}");
    using var reader = new MhwGameReader();
    for (int n = 0; n < count; n++)
    {
        var r = reader.Poll();
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] 运行={r.GameRunning} 已连接={r.Attached} build={r.GameBuild} 表版本={r.MapVersion} 精确匹配={r.MapMatched} 消息={r.Message} 怪物数={r.Monsters.Count}");
        foreach (var m in r.Monsters)
        {
            Console.WriteLine($"   {(m.IsTarget ? "★ " : "  ")}{m.Info.Name} ({m.Info.Em} / id {m.Info.GameId}) HP {m.Hp:0}/{m.MaxHp:0} ({m.HpPercent:0.0}%) " +
                              $"可捕捉={(m.CanCapture ? m.CapturePercent + "%" : "否")} 现在可捕捉={m.IsCapturableNow} 地址=0x{m.Address:X} 动作={m.ActionRef}");
            if (n == 0)
            {
                var stars = string.Join(" ", new[] { "fire", "water", "thunder", "ice", "dragon" }.Select(k => $"{MonsterHudCatalog.ElementCn(k)}{m.Info.Star(k)}"));
                Console.WriteLine($"      弱点: {stars}");
            }
        }
        if (n < count - 1) System.Threading.Thread.Sleep(500);
    }
    return 0;
}