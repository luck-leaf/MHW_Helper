using MhwSave.Core;
using MhwSave.Core.Loadout;

// 排查「库里明明有 超心·加护珠，配装却拆成 超心·整备 + 全开·加护 两颗」：
//   1) 打印库存里与 超会心 / 精灵加护 相关的珠子（itemId / 词条 / 数量）
//   2) 打印 catalog 里名字含 超心 / 加护 的全部（含库存 0）
//   3) 用「超会心 1 + 精灵加护 1」跑一次求解，看实际插了什么

const string SavePath = @"D:\steam\userdata\912486813\582010\remote\SAVEDATA1000";

var save = MhwSaveFile.Load(SavePath);
var slot = save.Slots.FirstOrDefault(s => !s.IsEmpty && s.DisplayName.Contains("叶子"))
           ?? save.Slots.First(s => !s.IsEmpty);
Console.WriteLine($"角色「{slot.DisplayName}」HR{slot.HunterRank} MR{slot.MasterRank}");

var stock = new Dictionary<int, int>();
foreach (var d in slot.Box.Decorations)
{
    int id = (int)d.ItemId;
    stock[id] = stock.TryGetValue(id, out int v) ? v + (int)d.Quantity : (int)d.Quantity;
}
Console.WriteLine($"库存珠子 {stock.Count} 种 / {stock.Values.Sum()} 颗，catalog {DecorationCatalog.Count} 条");

static string SkillText(IReadOnlyList<DecorationCatalog.SkillGrant>? sk) =>
    sk == null || sk.Count == 0 ? "—" : string.Join(" / ", sk.Select(s => $"{s.Name}+{s.Level}"));

Console.WriteLine();
Console.WriteLine("=== A. 库存里带「超会心」「精灵加护」词条的珠子（按库存 id 查 catalog）===");
foreach (var kv in stock.OrderByDescending(k => k.Value))
{
    var info = DecorationCatalog.Lookup((uint)kv.Key);
    bool hit = info != null && info.Skills.Any(s => s.Name is "超会心" or "精灵加护");
    if (!hit) continue;
    Console.WriteLine($"  id={kv.Key,5} {(info!.NameCn),-14} 槽{info.Slot} {SkillText(info.Skills),-28} ×{kv.Value}");
}

Console.WriteLine();
Console.WriteLine("=== B. catalog 里名字含「超心」「加护」的全部 ===");
foreach (var i in DecorationCatalog.All
             .Where(c => c.NameCn.Contains("超心") || c.NameCn.Contains("加护"))
             .OrderBy(c => c.Id))
{
    int q = stock.TryGetValue(i.Id, out int vv) ? vv : 0;
    Console.WriteLine($"  id={i.Id,5} {i.NameCn,-14} 槽{i.Slot} R{i.Rarity,-2} {SkillText(i.Skills),-28} 库存={q}");
}

Console.WriteLine();
Console.WriteLine("=== C. 库存里所有「超心·X」/「X·加护」形态的双词条珠 ===");
foreach (var kv in stock.OrderBy(k => k.Key))
{
    var info = DecorationCatalog.Lookup((uint)kv.Key);
    if (info == null || info.Skills.Count < 2) continue;
    if (!info.NameCn.StartsWith("超心") && !info.NameCn.Contains("·加护")) continue;
    Console.WriteLine($"  id={kv.Key,5} {info.NameCn,-14} 槽{info.Slot} {SkillText(info.Skills),-28} ×{kv.Value}");
}

static void RunSolve(string label, List<SkillGoal> goals, Dictionary<int, int> stock, bool unlimited)
{
    Console.WriteLine();
    Console.WriteLine($"=== {label} ===");
    var opt = new LoadoutOptions
    {
        UseOnlyOwnedDecorations = !unlimited,
        DecorationStock = stock,
        MaxResults = 3,
        TimeBudgetMs = 4000,
        Mode = LoadoutMode.GearFirst,
    };
    var rep = LoadoutSolver.Solve(goals, opt);
    Console.WriteLine($"  结果 {rep.Results.Count} 套 / {rep.ElapsedMs}ms  备注：{rep.Note}");
    int k = 0;
    foreach (var r in rep.Results)
    {
        k++;
        Console.WriteLine($"  #{k} {r.Headline}  孔位 {r.SlotText}  {r.EmptySlotText}");
        Console.WriteLine($"     防具：{r.PieceLine}  护石 {r.CharmName}");
        Console.WriteLine($"     珠子：{(r.Decorations.Count == 0 ? "无" : string.Join(" | ", r.Decorations.Select(d => $"{d.HostName}:{d.DecoName}({d.GainText})")))}");
        Console.WriteLine($"     技能：{r.PriorityLine}");
    }
}

RunSolve("D1. 目标 超会心1(必须) + 精灵加护1(必须)，只用库存珠子",
    new List<SkillGoal> { new("超会心", 1, 0, GoalTier.Must), new("精灵加护", 1, 1, GoalTier.Must) },
    stock, false);

RunSolve("D2. 目标 超会心1 + 精灵加护1，珠子不限（对照，看理想解会不会用 超心·加护）",
    new List<SkillGoal> { new("超会心", 1, 0, GoalTier.Must), new("精灵加护", 1, 1, GoalTier.Must) },
    stock, true);

// 复现用户截图的场景：四项目标一起提，珠子得同时补看破/纳刀/超会心/加护
RunSolve("D3. 看破1 + 纳刀术2 + 超会心1 + 精灵加护1（都是尽量）",
    new List<SkillGoal>
    {
        new("看破", 3, 0, GoalTier.Want), new("纳刀术", 2, 1, GoalTier.Want),
        new("超会心", 2, 2, GoalTier.Want), new("精灵加护", 2, 3, GoalTier.Want),
    }, stock, false);

RunSolve("D4. 看破1 + 纳刀术2 + 超会心1 + 精灵加护1（都是必须）",
    new List<SkillGoal>
    {
        new("看破", 1, 0, GoalTier.Must), new("纳刀术", 2, 1, GoalTier.Must),
        new("超会心", 1, 2, GoalTier.Must), new("精灵加护", 1, 3, GoalTier.Must),
    }, stock, false);

// 用户截图的孔位是 4-4-4-1-1-1-1（只有 3 个大槽），说明用了「按存档解锁」的窄候选
var unlocked = UnlockedGear.From(slot);
Console.WriteLine();
Console.WriteLine($"按存档解锁：防具 {unlocked.ArmorNames.Count} 件 / 武器 {unlocked.WeaponNames.Count} 把");

static void RunSolveUnlocked(string label, List<SkillGoal> goals, Dictionary<int, int> stock,
                             IReadOnlySet<string> armor, LoadoutMode mode)
{
    Console.WriteLine();
    Console.WriteLine($"=== {label} ===");
    var opt = new LoadoutOptions
    {
        UseOnlyOwnedDecorations = true,
        DecorationStock = stock,
        MaxResults = 4,
        TimeBudgetMs = 6000,
        Mode = mode,
        MaxArmorRarity = 12,
        MaxCharmRarity = 12,
        CraftableArmor = armor,
    };
    var rep = LoadoutSolver.Solve(goals, opt);
    Console.WriteLine($"  结果 {rep.Results.Count} 套 / {rep.ElapsedMs}ms  备注：{rep.Note}");
    int k = 0;
    foreach (var r in rep.Results)
    {
        k++;
        Console.WriteLine($"  #{k} {r.Headline}  孔位 {r.SlotText}  {r.EmptySlotText}  珠子浪费 {r.DecoWaste}");
        Console.WriteLine($"     防具：{r.PieceLine}");
        Console.WriteLine($"     珠子：{(r.Decorations.Count == 0 ? "无" : string.Join(" | ", r.Decorations.Select(d => $"{d.HostName}:{d.DecoName}({d.GainText})")))}");
        Console.WriteLine($"     技能：{r.PriorityLine}");
    }
}

var fourGoals = new List<SkillGoal>
{
    new("看破", 2, 0, GoalTier.Must), new("纳刀术", 2, 1, GoalTier.Want),
    new("超会心", 2, 2, GoalTier.Want), new("精灵加护", 2, 3, GoalTier.Want),
};
RunSolveUnlocked("D5. 按存档解锁 + 看破2/纳刀术2/超会心2/精灵加护2（装备优先）",
    fourGoals, stock, unlocked.ArmorNames, LoadoutMode.GearFirst);
RunSolveUnlocked("D6. 同上（珠子优先）",
    fourGoals, stock, unlocked.ArmorNames, LoadoutMode.DecoFirst);

// 8 项目标的极端档：看浪费到底出在哪几套上
RunSolveUnlocked("D7. 8 项目标（珠子优先）",
    new List<SkillGoal>
    {
        new("看破", 4, 0, GoalTier.Must), new("攻击", 3, 1, GoalTier.Must),
        new("超会心", 3, 2, GoalTier.Want), new("弱点特效", 3, 3, GoalTier.Want),
        new("挑战者", 3, 4, GoalTier.Want), new("纳刀术", 2, 5, GoalTier.Want),
        new("精灵加护", 2, 6, GoalTier.Want), new("体术", 2, 7, GoalTier.Want),
    }, stock, unlocked.ArmorNames, LoadoutMode.DecoFirst);

// ── D8：合成库存，复现用户截图那一幕（只有 4 级双词条珠可用） ──
int IdOf(string namePart) => DecorationCatalog.All.First(c => c.NameCn.Contains(namePart)).Id;
var synth = new Dictionary<int, int>
{
    [IdOf("超心·加护")] = 1,
    [IdOf("超心·整备")] = 1,
    [IdOf("全开·加护")] = 1,
    [IdOf("速纳·达人")] = 1,
    [IdOf("速纳·匠")] = 1,
};
Console.WriteLine();
Console.WriteLine("合成库存：" + string.Join("、", synth.Keys.Select(k => DecorationCatalog.Lookup((uint)k)!.NameCn)));

RunSolveUnlocked("D8. 合成库存 + 看破1/纳刀术2/超会心1/精灵加护1（都尽量）—— 该用 超心·加护 一颗解决两项",
    new List<SkillGoal>
    {
        new("看破", 3, 0, GoalTier.Want), new("纳刀术", 2, 1, GoalTier.Want),
        new("超会心", 2, 2, GoalTier.Want), new("精灵加护", 3, 3, GoalTier.Want),
    }, synth, unlocked.ArmorNames, LoadoutMode.GearFirst);

RunSolveUnlocked("D9. 同上（珠子优先）",
    new List<SkillGoal>
    {
        new("看破", 3, 0, GoalTier.Want), new("纳刀术", 2, 1, GoalTier.Want),
        new("超会心", 2, 2, GoalTier.Want), new("精灵加护", 3, 3, GoalTier.Want),
    }, synth, unlocked.ArmorNames, LoadoutMode.DecoFirst);
var batches = new (string Name, SkillGoal[] Goals)[]
{
    ("看破2/纳刀2/超心2/加护2", new[]
    {
        new SkillGoal("看破", 2, 0, GoalTier.Must), new SkillGoal("纳刀术", 2, 1, GoalTier.Want),
        new SkillGoal("超会心", 2, 2, GoalTier.Want), new SkillGoal("精灵加护", 2, 3, GoalTier.Want),
    }),
    ("看破3/超心3/加护1", new[]
    {
        new SkillGoal("看破", 3, 0, GoalTier.Must), new SkillGoal("超会心", 3, 1, GoalTier.Want),
        new SkillGoal("精灵加护", 1, 2, GoalTier.Want),
    }),
    ("攻击2/超心2/加护2/体术2", new[]
    {
        new SkillGoal("攻击", 2, 0, GoalTier.Must), new SkillGoal("超会心", 2, 1, GoalTier.Want),
        new SkillGoal("精灵加护", 2, 2, GoalTier.Want), new SkillGoal("体术", 2, 3, GoalTier.Want),
    }),
    ("弱特2/超心2/看破2/挑战2", new[]
    {
        new SkillGoal("弱点特效", 2, 0, GoalTier.Must), new SkillGoal("超会心", 2, 1, GoalTier.Must),
        new SkillGoal("看破", 2, 2, GoalTier.Want), new SkillGoal("挑战者", 2, 3, GoalTier.Want),
    }),
    ("纳刀2/超心2/加护2/整备2", new[]
    {
        new SkillGoal("纳刀术", 2, 0, GoalTier.Must), new SkillGoal("超会心", 2, 1, GoalTier.Want),
        new SkillGoal("精灵加护", 2, 2, GoalTier.Want), new SkillGoal("整备", 2, 3, GoalTier.Want),
    }),
    ("看破4/攻击3/超心2", new[]
    {
        new SkillGoal("看破", 4, 0, GoalTier.Must), new SkillGoal("攻击", 3, 1, GoalTier.Must),
        new SkillGoal("超会心", 2, 2, GoalTier.Want),
    }),
    // 槽位吃紧的极端场景：8 项目标，珠子得同时兼顾，最容易暴露「拆双珠」的短视
    ("8项 看破4/攻击3/超心3/弱特3/挑战3/纳刀2/加护2/体术2", new[]
    {
        new SkillGoal("看破", 4, 0, GoalTier.Must), new SkillGoal("攻击", 3, 1, GoalTier.Must),
        new SkillGoal("超会心", 3, 2, GoalTier.Want), new SkillGoal("弱点特效", 3, 3, GoalTier.Want),
        new SkillGoal("挑战者", 3, 4, GoalTier.Want), new SkillGoal("纳刀术", 2, 5, GoalTier.Want),
        new SkillGoal("精灵加护", 2, 6, GoalTier.Want), new SkillGoal("体术", 2, 7, GoalTier.Want),
    }),
    ("6项 看破3/超心3/加护2/体术2/回避2/整备2", new[]
    {
        new SkillGoal("看破", 3, 0, GoalTier.Must), new SkillGoal("超会心", 3, 1, GoalTier.Must),
        new SkillGoal("精灵加护", 2, 2, GoalTier.Want), new SkillGoal("体术", 2, 3, GoalTier.Want),
        new SkillGoal("回避性能", 2, 4, GoalTier.Want), new SkillGoal("整备", 2, 5, GoalTier.Want),
    }),
};

string legacyTag = Environment.GetEnvironmentVariable("MHW_DECO_LEGACY") == "1" ? "旧评分" : "新评分";
Console.WriteLine();
Console.WriteLine($"=== E. 批量插珠浪费对照（{legacyTag}） ===");
int totalSets = 0, dirtySets = 0, totalWaste = 0, totalMs = 0, mustBad = 0;
foreach (var (name, gs) in batches)
{
    foreach (var mode in new[] { LoadoutMode.GearFirst, LoadoutMode.DecoFirst })
    {
        var opt = new LoadoutOptions
        {
            UseOnlyOwnedDecorations = true,
            DecorationStock = stock,
            MaxResults = 12,
            TimeBudgetMs = 6000,
            Mode = mode,
            MaxArmorRarity = 12,
            MaxCharmRarity = 12,
            CraftableArmor = unlocked.ArmorNames,
        };
        var rep = LoadoutSolver.Solve(gs.ToList(), opt);
        int dirty = rep.Results.Count(r => r.DecoWaste > 0);
        int waste = rep.Results.Sum(r => r.DecoWaste);
        int bad = rep.Results.Count(r => r.MustUnmet > 0);
        totalSets += rep.Results.Count;
        dirtySets += dirty;
        totalWaste += waste;
        totalMs += rep.ElapsedMs;
        mustBad += bad;
        string modeCn = mode == LoadoutMode.GearFirst ? "装备优先" : "珠子优先";
        Console.WriteLine($"  {name,-28} {modeCn}  套 {rep.Results.Count,2}  必须未达 {bad,2}  有浪费 {dirty,2}  浪费 {waste,3}  {rep.ElapsedMs,5}ms");
    }
}
Console.WriteLine($"  合计：{totalSets} 套 / 必须未达 {mustBad} 套 / 有浪费 {dirtySets} 套 / 浪费合计 {totalWaste} 级 / 耗时 {totalMs}ms");
