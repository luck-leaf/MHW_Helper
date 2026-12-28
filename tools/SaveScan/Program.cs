using MhwSave.Core;
using MhwSave.Core.Loadout;

// 验收：① 活动票券装备不再被稀有度上界砍掉；② 排除装备真的不进候选。

const string SavePath = @"D:\steam\userdata\912486813\582010\remote\SAVEDATA1000";

var db = MhwDatabase.Current;
var save = MhwSaveFile.Load(SavePath);
var slot = save.Slots.First(s => s.SlotNumber == 1);
var stock = slot.Box.Decorations
    .GroupBy(d => (int)d.ItemId)
    .ToDictionary(g => g.Key, g => g.Sum(x => (int)x.Quantity));

Console.WriteLine("── ① 票券放宽 ──");
foreach (int cap in new[] { 10, 9 })
{
    var beyond = db.AllArmorPieces.Where(p => p.Rarity > cap).ToList();
    var rescued = beyond.Where(p => ActivityTickets.UnlocksRegardlessOfRarity(p.Materials)).ToList();
    Console.WriteLine($"防具上界 R{cap}：超出 {beyond.Count} 件，其中活动票放行 {rescued.Count} 件");
    foreach (var p in rescued.Take(5))
        Console.WriteLine($"    {p.Name} R{p.Rarity} ← " +
            string.Join("/", p.Materials.Where(m => ActivityTickets.IsTicket(m.Name)).Select(m => m.Name)));

    var cb = db.Charms.Where(c => c.Rarity > cap).ToList();
    var cr = cb.Where(c => ActivityTickets.UnlocksRegardlessOfRarity(c.Materials)).ToList();
    Console.WriteLine($"护石上界 R{cap}：超出 {cb.Count} 个，放行 {cr.Count} 个（{string.Join("、", cr.Take(5).Select(c => c.Name))}）");

    // 主线票不能放行
    var dz = beyond.Where(p => p.Materials.Any(m => m.Name == "调查团票·大")).ToList();
    Console.WriteLine($"  抽查：R{cap} 以上含「调查团票·大」的 {dz.Count} 件，放行 " +
                      $"{dz.Count(p => ActivityTickets.UnlocksRegardlessOfRarity(p.Materials))} 件（应为 0）");
}

Console.WriteLine("\n── ② 排除装备 ──");
var goals = new List<SkillGoal> { new("看破", 7), new("攻击", 4) };
LoadoutOptions Opt(IReadOnlySet<string>? excl) => new()
{
    MaxArmorRarity = 12,
    MaxCharmRarity = 12,
    DecorationStock = stock,
    UseOnlyOwnedDecorations = true,
    TimeBudgetMs = 4000,
    ExcludedPieces = excl,
};

var r1 = LoadoutSolver.Solve(goals, Opt(null));
Console.WriteLine($"不排除：{r1.Results.Count} 套方案，{r1.ElapsedMs}ms");
if (r1.Results.Count == 0) { Console.WriteLine("没算出方案，跳过排除验证"); return; }

var top = r1.Results[0];
var names = top.Pieces.Select(p => p.Name).ToList();
Console.WriteLine("第一套：" + string.Join(" / ", names) + $"  护石 {top.CharmName}");

string victim = names[0];
var r2 = LoadoutSolver.Solve(goals, Opt(new HashSet<string> { victim }));
bool stillThere = r2.Results.Any(r => r.Pieces.Any(p => p.Name == victim));
Console.WriteLine($"排除「{victim}」：{r2.Results.Count} 套，该件是否仍出现 = {stillThere}（应为 False）");
var top2 = r2.Results.FirstOrDefault();
if (top2 != null) Console.WriteLine("排除后第一套：" + string.Join(" / ", top2.Pieces.Select(p => p.Name)));

// 排除护石
var charmName = top.CharmName;
if (!string.IsNullOrEmpty(charmName) && charmName != "—")
{
    var r3 = LoadoutSolver.Solve(goals, Opt(new HashSet<string> { charmName }));
    bool charmStill = r3.Results.Any(r => r.CharmName == charmName);
    Console.WriteLine($"排除护石「{charmName}」：{r3.Results.Count} 套，仍出现 = {charmStill}（应为 False）");
}

Console.WriteLine("\ndone");
