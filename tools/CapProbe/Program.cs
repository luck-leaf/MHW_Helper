// 排查「极意（上限解锁）软约束」到底有没有生效：
//   1) 打印 skillcaps 里 挑战者 的基础值与解锁来源（确认 skillcaps.json 被加载）
//   2) 用「挑战者 Lv7 必须 + 攻击 Lv4 必须」跑一次求解
//   3) 逐套打印：碎龙系列穿了几件、挑战者实际等级、上限解锁说明
using MhwSave.Core;
using MhwSave.Core.Loadout;

const string SavePath = @"D:\steam\userdata\912486813\582010\remote\SAVEDATA1000";

var db = MhwDatabase.Current;
Console.WriteLine($"库加载：{(string.IsNullOrEmpty(db.LoadError) ? "正常" : "失败 " + db.LoadError)}");
Console.WriteLine($"技能上限规则 {db.SkillCaps.Count} 条 / 全解放 {db.SkillCapUnlockAll.Count} 条");

if (db.SkillCaps.TryGetValue("挑战者", out var cap))
{
    Console.WriteLine($"挑战者：基础 Lv{cap.BaseMax} → 最终 Lv{cap.FinalMax}");
    foreach (var u in cap.Unlocks)
        Console.WriteLine($"   解锁来源 {u.Bonus} Lv{u.Level}（{u.Pieces} 件）  slug={(db.SetBonusByName.TryGetValue(u.Bonus, out var b) ? b.Slug : "?")}");
}
else Console.WriteLine("!! skillcaps 里没有「挑战者」");

var save = MhwSaveFile.Load(SavePath);
var slot = save.Slots.FirstOrDefault(s => !s.IsEmpty && s.DisplayName.Contains("叶子"))
           ?? save.Slots.First(s => !s.IsEmpty);
var stock = new Dictionary<int, int>();
foreach (var d in slot.Box.Decorations)
{
    int id = (int)d.ItemId;
    stock[id] = stock.TryGetValue(id, out int v) ? v + (int)d.Quantity : (int)d.Quantity;
}
Console.WriteLine($"角色「{slot.DisplayName}」MR{slot.MasterRank} · 库存珠子 {stock.Values.Sum()} 颗");

var goals = new List<SkillGoal>
{
    new("挑战者", 7, 0, GoalTier.Must),
    new("攻击", 4, 1, GoalTier.Must),
};
var opt = new LoadoutOptions
{
    UseOnlyOwnedDecorations = true,
    DecorationStock = stock,
    MaxResults = 6,
    TimeBudgetMs = 8000,
    Mode = LoadoutMode.GearFirst,
    MaxArmorRarity = 12,
};

var rep = LoadoutSolver.Solve(goals, opt);
Console.WriteLine();
Console.WriteLine($"结果 {rep.Results.Count} 套 / {rep.ElapsedMs}ms  {rep.Note}");
int k = 0;
foreach (var r in rep.Results)
{
    k++;
    int bazel = r.Pieces.Count(p => p.BonusName.Contains("碎龙"));
    Console.WriteLine($"#{k} {r.Headline}  碎龙件数 {bazel}");
    Console.WriteLine($"    防具 {r.PieceLine}");
    Console.WriteLine($"    套装 {(r.BonusLine)}");
    Console.WriteLine($"    技能 {r.PriorityLine}");
    foreach (var n in r.CapNotes) Console.WriteLine($"    极意 {n}");
    if (r.CapNotes.Count == 0) Console.WriteLine("    极意 （无说明）");
}

// ── 场景 B：把所有能解锁挑战者上限的件都排掉，验证「凑不出极意」的兜底是否如实标注 ──
Console.WriteLine();
Console.WriteLine("=== B. 排除 碎龙 / 生还者 / 黑龙 全部件，逼出「上限没解锁」的兜底路径 ===");
var exclude = db.AllArmorPieces
    .Where(p => p.BonusName.Contains("碎龙") || p.BonusName.Contains("生还者") || p.BonusName.Contains("黑龙"))
    .Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
Console.WriteLine($"排除 {exclude.Count} 件");

var opt2 = new LoadoutOptions
{
    UseOnlyOwnedDecorations = true,
    DecorationStock = stock,
    MaxResults = 3,
    TimeBudgetMs = 8000,
    Mode = LoadoutMode.GearFirst,
    MaxArmorRarity = 12,
    ExcludedPieces = exclude,
};
var rep2 = LoadoutSolver.Solve(goals, opt2);
Console.WriteLine($"结果 {rep2.Results.Count} 套 / {rep2.ElapsedMs}ms  {rep2.Note}");
k = 0;
foreach (var r in rep2.Results)
{
    k++;
    Console.WriteLine($"#{k} {r.Headline}");
    Console.WriteLine($"    技能 {r.PriorityLine}");
    foreach (var n in r.CapNotes) Console.WriteLine($"    极意 {n}");
}
