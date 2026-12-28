using System.Text;
using MhwSave.Core;

// 验证 2025 版存档的「加工屋解锁位图」（smithy）并建立 装备 ID → 自建库 的映射：
//   smithy 在槽内 0x1A4394 / 2384B：14 个武器位图（各 64B @ i*0x40）+ 5 个防具位图（各 128B @ 0x380 + i*0x80）
//   位 n = 装备原始 id n，字节内 LSB 在前。
// 交叉校验：装备箱里已拥有的防具位必须为 1（守护者α+ id520 例外）。

const string SavePath = @"D:\steam\userdata\912486813\582010\remote\SAVEDATA1000";
const string TsvPath = @"C:\Users\Master\xwechat_files\wxid_4f2mrn6sv4k022_59d6\msg\file\2026-12\mhw_save_tools\equipment_names.tsv";

const int SlotBase = 0x3010D8;
const int SlotStride = 0x209AC0;
const int OffSmithy = 0x1A4394;
const int OffEquipment = 0x11A630;

var save = MhwSaveFile.Load(SavePath);
var d = save.Data;
var db = MhwDatabase.Current;
Console.WriteLine($"文件 {d.Length:N0} 字节 = 0x{d.Length:X} · SHA1 校验 {save.HashValid}");

var names = new Dictionary<(int Cat, int Type, int Id), (string Chs, string Eng)>();
foreach (var line in File.ReadLines(TsvPath, Encoding.UTF8).Skip(1))
{
    var p = line.Split('\t');
    if (p.Length < 5) continue;
    if (!int.TryParse(p[0], out int cat) || !int.TryParse(p[1], out int type) || !int.TryParse(p[2], out int id)) continue;
    names[(cat, type, id)] = (p[3], p[4]);
}
Console.WriteLine($"名字表 {names.Count} 条");

string[] WeaponTypes = { "大剑", "片手剑", "双剑", "太刀", "大锤", "狩猎笛", "长枪", "铳枪", "斩斧", "盾斧", "操虫棍", "轻弩", "重弩", "弓" };
string[] OurParts = { "头", "胸", "腕", "腰", "腿" };
string[] PartEn = { "head", "chest", "arms", "waist", "legs" };

static HashSet<int> ReadBits(byte[] d, int offset, int bitCount)
{
    var set = new HashSet<int>();
    for (int bit = 0; bit < bitCount; bit++)
        if (((d[offset + (bit >> 3)] >> (bit & 7)) & 1) != 0) set.Add(bit);
    return set;
}

int mySlot = -1;
for (int i = 0; i < 3; i++)
{
    int b = SlotBase + i * SlotStride;
    string nm = Encoding.UTF8.GetString(d, b + 4, 64).TrimEnd('\0');
    int hr = BitConverter.ToInt32(d, b + 68);
    int mr = BitConverter.ToInt32(d, b + 72);
    int pt = BitConverter.ToInt32(d, b + 92);
    Console.WriteLine($"槽{i}：名字「{nm}」HR{hr} MR{mr} 游玩 {pt / 3600.0:F1} h{(pt == 0 ? "（空槽）" : "")}");
    if (pt != 0 && nm.Contains("叶子")) mySlot = i;
}
if (mySlot < 0) { Console.WriteLine("没找到目标角色槽"); return; }

int b0 = SlotBase + mySlot * SlotStride;
int smBase = b0 + OffSmithy;
var bits = new List<HashSet<int>>();
for (int k = 0; k < 5; k++) bits.Add(ReadBits(d, smBase + 0x380 + k * 0x80, 1024));
var wbits = new List<HashSet<int>>();
for (int k = 0; k < 14; k++) wbits.Add(ReadBits(d, smBase + k * 0x40, 512));

Console.WriteLine($"\n── 槽{mySlot} 位图 ──");
for (int k = 0; k < 5; k++) Console.WriteLine($"  防具·{OurParts[k]}：{bits[k].Count} 位，最大 id {(bits[k].Count > 0 ? bits[k].Max() : -1)}");
for (int k = 0; k < 14; k++)
    if (wbits[k].Count > 0) Console.WriteLine($"  武器·{WeaponTypes[k]}：{wbits[k].Count} 位，最大 id {wbits[k].Max()}");

int ownedArmor = 0, okA = 0, g520 = 0, ownedWeapon = 0, okW = 0;
var badA = new List<string>();
var badW = new List<string>();
for (int n = 0; n < 2500; n++)
{
    int e = b0 + OffEquipment + n * 126;
    int cat = BitConverter.ToInt32(d, e + 4);
    int typ = BitConverter.ToInt32(d, e + 8);
    int id = BitConverter.ToInt32(d, e + 12);
    if (id == 0) continue;
    if (cat == 0 && typ is >= 0 and <= 4)
    {
        ownedArmor++;
        if (id == 520) { g520++; continue; }
        if (bits[typ].Contains(id)) okA++;
        else badA.Add($"{OurParts[typ]}#{id}");
    }
    else if (cat == 1 && typ is >= 0 and <= 13)
    {
        ownedWeapon++;
        if (wbits[typ].Contains(id)) okW++;
        else badW.Add($"{WeaponTypes[typ]}#{id}");
    }
}
Console.WriteLine($"\n── 交叉校验 ──");
Console.WriteLine($"防具箱 {ownedArmor} 件：位=1 {okA} 件，守护者α+ id520 {g520} 件" +
                  (badA.Count > 0 ? $"，反例 {badA.Count}：{string.Join("、", badA.Take(6))}" : "，无反例"));
Console.WriteLine($"武器箱 {ownedWeapon} 把：位=1 {okW} 把" +
                  (badW.Count > 0 ? $"，位=0 的 {badW.Count} 把（应为初始赠品）：{string.Join("、", badW.Take(6))}" : ""));

var ourBySlug = db.Weapons.Where(w => !string.IsNullOrEmpty(w.Slug))
    .GroupBy(w => w.Slug.Trim(), StringComparer.OrdinalIgnoreCase)
    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
int wMapped = 0, wUnmapped = 0;
for (int k = 0; k < 14; k++)
    foreach (int id in wbits[k])
        if (names.TryGetValue((1, k, id), out var nm) && ourBySlug.ContainsKey(nm.Eng)) wMapped++;
        else wUnmapped++;
Console.WriteLine($"\n武器映射（英文 slug）：位图 {wMapped + wUnmapped} 位 → 命中 {wMapped} / 未命中 {wUnmapped}");

static string CommonPrefix(List<string> list)
{
    var toks = list.Select(n => n.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList();
    int len = toks.Min(t => t.Length);
    var keep = new List<string>();
    for (int i = 0; i < len; i++)
    {
        string w = toks[0][i];
        if (toks.All(t => t[i] == w)) keep.Add(w); else break;
    }
    return string.Join(" ", keep);
}

static string Key(string s) => s.Replace(" ", "").Replace("　", "").ToLowerInvariant();

// 名字 → (去掉变体后缀的基名, 变体)：如 "Dodogama Helm α+" → ("Dodogama Helm", "α+")
static (string Base, string Variant) SplitVariant(string eng)
{
    var m = System.Text.RegularExpressions.Regex.Match(eng.Trim(), @"^(.*?)\s*(α\+|β\+|γ\+|α|β|γ)$");
    return m.Success ? (m.Groups[1].Value.Trim(), m.Groups[2].Value) : (eng.Trim(), "");
}

var slugDict = new Dictionary<string, ArmorSetDto>(StringComparer.OrdinalIgnoreCase);
foreach (var s in db.ArmorSets)
{
    var (sb, sv) = SplitVariant(s.Slug);
    slugDict[$"{sb}|{sv}"] = s;
}

// 套装 slug 是 "Dodogama α+"，装备英文名是 "Dodogama Helm α+"：变体一致 + 基名按词前缀收缩即可命中
ArmorSetDto? MatchSet(string engName)
{
    var (nb, nv) = SplitVariant(engName);
    var toks = nb.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    for (int n = toks.Length; n >= 1; n--)
        if (slugDict.TryGetValue(string.Join(" ", toks.Take(n)) + "|" + nv, out var set)) return set;
    return null;
}

int mapped = 0, unmapped = 0;
var unmappedSample = new List<string>();
var unlockedPieces = new List<ArmorPieceDto>();
for (int k = 0; k < 5; k++)
{
    foreach (int id in bits[k])
    {
        ArmorPieceDto? found = null;
        if (names.TryGetValue((0, k, id), out var nm0))
        {
            var set = MatchSet(nm0.Eng);
            if (set != null) found = set.Pieces.FirstOrDefault(p => p.Part == PartEn[k] || p.PartCn == OurParts[k]);
        }
        if (found != null) { mapped++; unlockedPieces.Add(found); }
        else
        {
            unmapped++;
            if (unmappedSample.Count < 200)
                unmappedSample.Add($"{OurParts[k]}#{id}:{(names.TryGetValue((0, k, id), out var q) ? q.Chs : "?")}");
        }
    }
}
Console.WriteLine($"已解锁防具位映射：命中 {mapped} / 未命中 {unmapped}（{mapped * 100.0 / Math.Max(1, mapped + unmapped):F1}%）");
Console.WriteLine("  未命中样例：" + string.Join("、", unmappedSample));

// 全量诊断：名字表里所有非幻化套装，哪些对不上我们库
var allSets = names
    .Where(kv => kv.Key.Cat == 0 && kv.Key.Type is >= 0 and <= 4 && !kv.Value.Eng.Contains("Layered"))
    .GroupBy(kv => kv.Key.Id)
    .Select(g => new
    {
        Id = g.Key,
        Eng = g.OrderBy(x => x.Key.Type).First().Value.Eng,
        Chs = g.OrderBy(x => x.Key.Type).First().Value.Chs,
        Parts = g.Count()
    })
    .OrderBy(x => x.Id)
    .ToList();
var noMatch = allSets.Where(x => MatchSet(x.Eng) == null).ToList();
Console.WriteLine($"\n名字表非幻化防具套装 {allSets.Count} 个，其中对不上我们库 {noMatch.Count} 个：");
foreach (var x in noMatch)
{
    var (b, v) = SplitVariant(x.Eng);
    Console.WriteLine($"    id={x.Id} 件数{x.Parts} {x.Chs} | {b}｜{v}");
}

Console.WriteLine($"\n我们库里「已解锁」护具 {unlockedPieces.Count} 件，稀有度分布：" +
    string.Join("  ", unlockedPieces.GroupBy(p => p.Rarity).OrderBy(g => g.Key).Select(g => $"R{g.Key}:{g.Count()}")));
Console.WriteLine("  最高稀有度样例：" +
    string.Join("、", unlockedPieces.OrderByDescending(p => p.Rarity).Take(8).Select(p => $"{p.Name} R{p.Rarity}")));

// ── 端到端：用产品里的 UnlockMap / UnlockedGear 求解，校验每件都在白名单内 ──
var slotObj = save.Slots.First(s => s.SlotNumber == mySlot);
var gear = UnlockedGear.From(slotObj);
Console.WriteLine($"\nUnlockedGear（产品代码）：防具 {gear.ArmorNames.Count} 件 / 武器 {gear.WeaponNames.Count} 把，" +
                  $"未映射 {gear.ArmorUnmapped} / {gear.WeaponUnmapped}");
if (gear.UnmappedArmorBits.Count > 0)
    Console.WriteLine("  未映射位：" + string.Join("、",
        gear.UnmappedArmorBits.Select(b => $"{OurParts[b.Part]}#{b.Id}")));

var goals = new List<MhwSave.Core.Loadout.SkillGoal>
{
    new("看破", 7, 0, MhwSave.Core.Loadout.GoalTier.Must),
    new("攻击", 4, 0, MhwSave.Core.Loadout.GoalTier.Want),
};

MhwSave.Core.Loadout.LoadoutOptions Opt(IReadOnlySet<string>? craftable) => new()
{
    MaxArmorRarity = 12,
    MaxCharmRarity = 9,
    UseOnlyOwnedDecorations = false,
    CraftableArmor = craftable,
    MaxResults = 6,
    TimeBudgetMs = 4000,
};

foreach (var (label, allow) in new (string, IReadOnlySet<string>?)[]
         { ("不限稀有度", null), ("按存档解锁", gear.ArmorNames) })
{
    var rep = MhwSave.Core.Loadout.LoadoutSolver.Solve(goals, Opt(allow));
    int outside = 0;
    var bad = new List<string>();
    foreach (var r in rep.Results)
        foreach (var p in r.Pieces)
            if (allow != null && !allow.Contains(p.Name)) { outside++; if (bad.Count < 4) bad.Add(p.Name); }

    Console.WriteLine($"\n【{label}】{rep.Results.Count} 套 / {rep.ElapsedMs} ms · {rep.Note}");
    foreach (var r in rep.Results.Take(3))
        Console.WriteLine($"    {r.PieceLine} · 护石 {r.CharmName} · 防御 {r.Defense}");
    if (allow != null)
        Console.WriteLine($"    越界检查：不在白名单里的件 {outside} 个" + (bad.Count > 0 ? $"（{string.Join("、", bad)}）" : "（通过）"));
}

// 太刀的解锁/未解锁对照（用于界面上的「未解锁」标记抽检）
var lsLocked = db.Weapons.Where(x => x.TypeCn == "太刀" && !gear.WeaponNames.Contains(x.Name))
    .OrderByDescending(x => x.Rarity).Take(4).Select(x => $"{x.Name} R{x.Rarity}").ToList();
var lsOpen = db.Weapons.Where(x => x.TypeCn == "太刀" && gear.WeaponNames.Contains(x.Name))
    .OrderByDescending(x => x.Rarity).Take(4).Select(x => $"{x.Name} R{x.Rarity}").ToList();
Console.WriteLine("\n太刀未解锁的最高 4 把：" + string.Join("、", lsLocked));
Console.WriteLine("太刀已解锁的最高 4 把：" + string.Join("、", lsOpen));

static class Zh
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int LCMapStringEx(string lpLocaleName, uint dwMapFlags, string lpSrcStr, int cchSrc,
        [System.Runtime.InteropServices.Out] StringBuilder lpDestStr, int cchDest,
        IntPtr lpVersionInformation, IntPtr lpReserved, IntPtr sortHandle);

    const uint LCMAP_SIMPLIFIED_CHINESE = 0x02000000;

    public static string ToSimplified(string src)
    {
        if (string.IsNullOrEmpty(src)) return src;
        var sb = new StringBuilder(src.Length + 16);
        int n = LCMapStringEx("zh-CN", LCMAP_SIMPLIFIED_CHINESE, src, src.Length, sb, sb.Capacity, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (n <= 0) return src;
        if (n > sb.Capacity)
        {
            sb = new StringBuilder(n + 8);
            n = LCMapStringEx("zh-CN", LCMAP_SIMPLIFIED_CHINESE, src, src.Length, sb, sb.Capacity, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (n <= 0) return src;
        }
        return sb.ToString(0, n);
    }
}
