using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MhwSave.Core;

// 生成 src/MhwSave.Core/Data/unlockmap.json：
//   存档 smithy 位图里的「装备原始 id」→ 自建数据库里的名字。
// 名字来源：save-forge 的 equipment_names.tsv（category / type / id / 繁中名 / 英文名）。
// 武器：英文名与 weapons.json 的 slug 一一对应（3124/3124）。
// 防具：英文名 "Dodogama Helm α+" 按「变体一致 + 基名逐词收缩」匹配套装 slug（"Dodogama α+"）；
//       不中再用中文名兜底（5 件名的公共前缀 = 套装名，繁转简后与套装名比）。

const string TsvPath = @"C:\Users\Master\xwechat_files\wxid_4f2mrn6sv4k022_59d6\msg\file\2026-12\mhw_save_tools\equipment_names.tsv";
const string OutPath = @"E:\Project\MHW_Helper\src\MhwSave.Core\Data\unlockmap.json";

var db = MhwDatabase.Current;
if (!string.IsNullOrEmpty(db.LoadError)) Console.WriteLine("!! 库加载失败：" + db.LoadError);

// ── 读名字表 ──
var names = new Dictionary<(int Cat, int Type, int Id), (string Chs, string Eng)>();
foreach (var line in File.ReadLines(TsvPath, Encoding.UTF8).Skip(1))
{
    var p = line.Split('\t');
    if (p.Length < 5) continue;
    if (!int.TryParse(p[0], out int cat) || !int.TryParse(p[1], out int type) || !int.TryParse(p[2], out int id)) continue;
    names[(cat, type, id)] = (p[3].Replace('‧', '·').Replace('・', '·'), p[4].Trim());
}
Console.WriteLine($"名字表 {names.Count} 条");

// ── 武器：slug 精确匹配 ──
var weaponBySlug = db.Weapons.Where(w => !string.IsNullOrWhiteSpace(w.Slug))
    .GroupBy(w => w.Slug.Trim(), StringComparer.OrdinalIgnoreCase)
    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

var weaponMap = new Dictionary<int, string>[SmithyUnlocks.WeaponTypeCount];
for (int i = 0; i < weaponMap.Length; i++) weaponMap[i] = new Dictionary<int, string>();
int wHit = 0, wMiss = 0;
foreach (var ((cat, type, id), v) in names)
{
    if (cat != 1 || type is < 0 or >= SmithyUnlocks.WeaponTypeCount) continue;
    if (weaponBySlug.TryGetValue(v.Eng, out var w)) { weaponMap[type][id] = w.Name; wHit++; }
    else wMiss++;
}
Console.WriteLine($"武器：命中 {wHit} / 未命中 {wMiss}");

// ── 防具：英文走势 ──
static (string Base, string Variant) SplitVariant(string eng)
{
    var m = Regex.Match(eng.Trim(), @"^(.*?)\s*(α\+|β\+|γ\+|α|β|γ)$");
    return m.Success ? (m.Groups[1].Value.Trim(), m.Groups[2].Value) : (eng.Trim(), "");
}

var slugDict = new Dictionary<string, ArmorSetDto>(StringComparer.OrdinalIgnoreCase);
foreach (var s in db.ArmorSets)
{
    var (sb, sv) = SplitVariant(s.Slug);
    slugDict[$"{sb}|{sv}"] = s;
}

// 存档名字表里防具用的是「单件名 + 另一套英文名」，我们库的 slug 是套装名，两边对不上：
//   Kaiser Crown α   ← 我们叫 Teostra α     （炎王龙）
//   Empress Crown α  ← 我们叫 Lunastra α    （炎妃龙）
//   Vangis Helm β    ← 我们叫 Deviljho β    （恐暴龙）
//   Kulve Taroth's Fury α ← 我们叫 Kulve Taroth α（部位词在名字里）
//   Diver's Mask α / Ryu's Head α / Bushi Kabuto "Sabi" ← 所有格 + 部位词
// 所以匹配前先把单件名归一成套装基名：去所有格、去尾部部位词、再套别名表。
var partWords = new[]
{
    "Crown", "Helm", "Mail", "Vambraces", "Coil", "Greaves", "Faulds", "Braces",
    "Mask", "Head", "Hair", "Earrings", "Kabuto", "Headgear", "Hat", "Helmet", "Horn",
    "Fury", "Ire", "Malice", "Rage",
    // 和风格部位词（黎明武士 Bushi "Sabi"/"Homare" 用日式名：兜/胴/小手/腰/脛当）
    "Do", "Kote", "Koshi", "Suneate", "Sode", "Haidate", "Menpo",
    // 腰部件其余写法（黄金系用 Obi/Belt/Hakama，铁腕用 Faulds）
    "Obi", "Belt", "Hakama",
};

var engAliases = new (string From, string To)[]
{
    ("Kaiser", "Teostra"),         // 炎王龙
    ("Empress", "Lunastra"),       // 炎妃龙
    ("Vangis", "Deviljho"),        // 恐暴龙
    ("Safi Crested", "Safi'jiiva"),// 冥赤龙（存档名 Safi Crested Crown，库 slug Safi'jiiva α+）
};

string NormalizeBase(string b)
{
    b = b.Replace('’', '\'').Trim();
    b = Regex.Replace(b, @"'s\b", "");                      // Kulve Taroth's → Kulve Taroth
    var toks = b.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
    int before = toks.Count;
    toks.RemoveAll(t => partWords.Contains(t, StringComparer.OrdinalIgnoreCase));
    if (toks.Count == 0) return b;                          // 全被剔光就退回原样
    return string.Join(" ", toks);
}

string AliasOf(string baseName)
{
    foreach (var (from, to) in engAliases)
        if (baseName.Equals(from, StringComparison.OrdinalIgnoreCase))
            return to;
    return baseName;
}

// 逐级收缩：先按原样试（「Mosswine Mask α」的 slug 本身带 Mask），再试剔掉部位词的写法。
ArmorSetDto? TrySlug(string b, string v)
{
    if (string.IsNullOrWhiteSpace(b)) return null;
    var toks = b.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    for (int n = toks.Length; n >= 1; n--)
    {
        string cand = string.Join(" ", toks.Take(n));
        if (slugDict.TryGetValue(cand + "|" + v, out var set)) return set;
        string alias = AliasOf(cand);
        if (alias != cand && slugDict.TryGetValue(alias + "|" + v, out var set2)) return set2;
    }
    return null;
}

ArmorSetDto? MatchByEng(string engName)
{
    var (nb, nv) = SplitVariant(engName);
    if (TrySlug(nb, nv) is { } a) return a;
    string norm = NormalizeBase(nb);
    if (norm != nb && TrySlug(norm, nv) is { } b) return b;
    return null;
}

// ── 防具：中文兜底 ──
static string StripVariant(string s)
{
    s = s.Trim();
    foreach (var suf in new[] { "阿尔法+", "贝塔+", "伽马+", "阿尔法", "贝塔", "伽马", "α+", "β+", "γ+", "α", "β", "γ", "+" })
        if (s.EndsWith(suf, StringComparison.Ordinal)) return s[..^suf.Length].Trim();
    return s;
}

// 繁体/希腊字母变体 → 我们库用的中文写法（α → 阿尔法）
static (string Base, string Variant) SplitVariantChs(string s)
{
    s = s.Trim();
    (string Suf, string Word)[] table =
    {
        ("阿尔法+", "阿尔法"), ("贝塔+", "贝塔"), ("伽马+", "伽马"),
        ("阿尔法", "阿尔法"), ("贝塔", "贝塔"), ("伽马", "伽马"),
        ("α+", "阿尔法"), ("β+", "贝塔"), ("γ+", "伽马"),
        ("α", "阿尔法"), ("β", "贝塔"), ("γ", "伽马"),
    };
    foreach (var (suf, word) in table)
        if (s.EndsWith(suf, StringComparison.Ordinal)) return (s[..^suf.Length].Trim(), word);
    return (s, "");
}

// 日文汉字归一：存档名表里「精英·雷顎頭盔α」的「顎」是日文写法，库里是「颚」。
// （繁→简由 Zh.ToSimplified 负责，但「顎」不属于简体字表，得单独收。）
static string NormChs(string s) => s.Replace('顎', '颚').Replace('‧', '·').Replace('・', '·');

var setByChs = new Dictionary<string, ArmorSetDto>(StringComparer.Ordinal);
foreach (var s in db.ArmorSets)
    setByChs.TryAdd(s.Name.Replace('‧', '·').Replace('・', '·').Trim(), s);

// 件名索引：存档名归一后与库里某件名逐字相同（如「封龍耳飾α」→「封龙耳饰阿尔法」、
// 「黎明武士【寂】·身體」→「黎明武士【寂】·身体」）。这类不需要知道套装名也能认。
var pieceByName = new Dictionary<string, ArmorPieceDto>(StringComparer.Ordinal);
foreach (var s in db.ArmorSets)
    foreach (var p in s.Pieces)
        pieceByName.TryAdd(NormChs(p.Name), p);

var armorMap = new Dictionary<int, string>[SmithyUnlocks.ArmorPartCount];
var layeredMap = new Dictionary<int, string>[SmithyUnlocks.ArmorPartCount];
for (int i = 0; i < armorMap.Length; i++) { armorMap[i] = new(); layeredMap[i] = new(); }

int aEng = 0, aChs = 0, aChsName = 0, aChsTrim = 0, aMiss = 0, aLayered = 0, aDummy = 0;
var missSets = new List<string>();

// 名字表里防具的 id 是「部位内序号」，不是全局 id：头#233 是封印的眼罩，腰#233 是皇后腰甲，
// 两者毫无关系。早年按 id 单键分组会把它们混成一组 —— 腰#233 被「封印的眼罩」顶掉、
// 再也映射不出来。所以这里逐件处理，中文兜底留到第二遍按 id 组算公共前缀。
var pieces = names
    .Where(kv => kv.Key.Cat == 0 && kv.Key.Type is >= 0 and <= 4)
    .OrderBy(kv => kv.Key.Type).ThenBy(kv => kv.Key.Id)
    .ToList();

var pending = new List<((int Type, int Id) Key, string Chs)>();
var partNames = SmithyUnlocks.ArmorPartNames;

foreach (var kv in pieces)
{
    int part = kv.Key.Type, id = kv.Key.Id;
    // 幻化外观不是配装装备，进单独的 layeredMap：存档位图里也会置位，但要能和「真缺」区分开
    if (kv.Value.Eng.Contains("Layered", StringComparison.OrdinalIgnoreCase))
    {
        layeredMap[part][id] = NormChs(Zh.ToSimplified(kv.Value.Chs));
        aLayered++;
        continue;
    }
    // 名字表里有一批未启用的占位位：HARDUMMY / dummy013，不是真实装备
    if (kv.Value.Eng.Contains("HARDUMMY", StringComparison.OrdinalIgnoreCase) ||
        kv.Value.Chs.Contains("HARDUMMY", StringComparison.OrdinalIgnoreCase) ||
        kv.Value.Eng.Contains("dummy", StringComparison.OrdinalIgnoreCase) ||
        kv.Value.Eng.Contains("Invalid", StringComparison.OrdinalIgnoreCase)) { aDummy++; continue; }

    var set = MatchByEng(kv.Value.Eng);
    if (set == null) { pending.Add(((part, id), kv.Value.Chs)); continue; }

    var piece = set.Pieces.FirstOrDefault(p => p.PartCn == partNames[part]);
    if (piece != null) { armorMap[part][id] = piece.Name; aEng++; }
    else { aMiss++; missSets.Add($"{partNames[part]}#{id}:{kv.Value.Chs}({kv.Value.Eng})"); }
}

// ② 中文严格同名：存档名「繁→简 + 变体 α→阿尔法」后与库里某件名逐字相同
var remaining = new List<((int Type, int Id) Key, string Chs)>();
foreach (var x in pending)
{
    string norm = NormChs(Zh.ToSimplified(x.Chs));
    var (baseName, variantCn) = SplitVariantChs(norm);
    if (pieceByName.TryGetValue(baseName + variantCn, out var p) && p.PartCn == partNames[x.Key.Type])
    {
        armorMap[x.Key.Type][x.Key.Id] = p.Name;
        aChsName++;
    }
    else remaining.Add(x);
}

// ②b 中文逐级截断：存档件名尾部是部位词（腰带/护裙/下裳/鎧甲…），从尾部一个字一个字试，
// 截到「套装名 + 中文变体」能在库里命中、且该套装确实有这一部位的件，就认。
// 例：「精英·金色帶α」→「精英·金色阿尔法」→ 腰 =「精英·金色腰带阿尔法」。
var remaining2 = new List<((int Type, int Id) Key, string Chs)>();
foreach (var x in remaining)
{
    string norm = NormChs(Zh.ToSimplified(x.Chs));
    var (baseName, variantCn) = SplitVariantChs(norm);
    ArmorPieceDto? hit = null;
    for (int n = baseName.Length - 1; n >= 2 && hit == null; n--)
    {
        string cand = baseName[..n].TrimEnd('·', '・', ' ', '【', '】') + variantCn;
        if (cand.Length < 3) continue;
        if (setByChs.TryGetValue(cand, out var st))
            hit = st.Pieces.FirstOrDefault(p => p.PartCn == partNames[x.Key.Type]);
    }
    if (hit != null) { armorMap[x.Key.Type][x.Key.Id] = hit.Name; aChsTrim++; }
    else remaining2.Add(x);
}

// ③ 中文兜底：同 id 的几件名字（繁转简）公共前缀 = 套装名，再补回变体（α → 阿尔法）
foreach (var g in remaining2.GroupBy(x => x.Key.Id))
{
    var chsList = g.Select(x => NormChs(Zh.ToSimplified(x.Chs))).Distinct().ToList();
    string prefix = CommonPrefix(chsList);
    var (_, variant) = SplitVariantChs(chsList[0]);
    string key = StripVariant(prefix) + variant;
    ArmorSetDto? set = key.Length >= 2 && setByChs.TryGetValue(key, out var s2) ? s2 : null;

    foreach (var x in g)
    {
        var piece = set?.Pieces.FirstOrDefault(p => p.PartCn == partNames[x.Key.Type]);
        if (piece != null) { armorMap[x.Key.Type][x.Key.Id] = piece.Name; aChs++; }
        else { aMiss++; missSets.Add($"{partNames[x.Key.Type]}#{x.Key.Id}:{x.Chs}"); }
    }
}

Console.WriteLine($"防具：英文命中 {aEng} 件 / 中文同名 {aChsName} 件 / 中文截断 {aChsTrim} 件 / 中文套装兜底 {aChs} 件 / 幻化跳过 {aLayered} / 占位跳过 {aDummy} / 未映射 {aMiss} 件");
Console.WriteLine("  未映射件：" + string.Join("、", missSets.Take(40)) + (missSets.Count > 40 ? $" …共 {missSets.Count} 个" : ""));

// ── 写文件 ──
var payload = new
{
    version = 1,
    source = "save-forge equipment_names.tsv (2025-12)",
    generated = DateTime.Now.ToString("yyyy-MM-dd"),
    armor = armorMap,
    armorLayered = layeredMap,
    weapon = weaponMap,
};
var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
{
    WriteIndented = false,
    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
});
File.WriteAllText(OutPath, json, new UTF8Encoding(false));
Console.WriteLine($"\n写出 {OutPath}（{new FileInfo(OutPath).Length:N0} 字节）");
Console.WriteLine($"防具映射 {armorMap.Sum(m => m.Count)} 条 / 幻化映射 {layeredMap.Sum(m => m.Count)} 条 / 武器映射 {weaponMap.Sum(m => m.Count)} 条");

static string CommonPrefix(List<string> list)
{
    if (list.Count == 0) return "";
    string first = list[0];
    int len = first.Length;
    foreach (var s in list)
    {
        int i = 0;
        while (i < len && i < s.Length && s[i] == first[i]) i++;
        len = i;
    }
    return first[..len];
}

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
