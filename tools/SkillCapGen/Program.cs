// 生成 skillcaps.json：哪些技能要靠套装技能才能突破等级上限（游戏里叫「极意」）。
//
// 数据来源与推导：
//   1) 规则清单不靠手敲 —— 从我们自己的 setbonus.json 里逐条解析 desc。
//      每个套装技能的 desc 是按档位排的句子，形如
//        「Lv3 挑战者·极意 解放挑战者技能的 等级上限。」
//      第 i 句对应 ranks[i] 那一档，所以「游戏里 Lv3」与「穿几件」都能对上。
//      desc 里的技能名偶尔和库里的叫法不同（ＫＯ术 = 击晕术），靠 aliases 归一。
//   2) 基础上限 = skills.json 的 maxLevel − 2。依据：13 个受极意影响的技能，
//      skills.json 的 maxLevel 是「极意后的最终上限」，而游戏里极意统一抬 2 级；
//      攻击 / 看破这类没有极意的技能 maxLevel 本来就是 7，不在清单里，不受影响。
//      mhdatalab 的 skills.json 里 levels 也发满到最终上限，同样没有极意痕迹，所以没有更强的外部依据可引。
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

const string BonusPath = @"E:\Project\MHW_Helper\src\MhwSave.Core\Data\setbonus.json";
const string SkillPath = @"E:\Project\MHW_Helper\src\MhwSave.Core\Data\skills.json";
const string OutPath = @"E:\Project\MHW_Helper\src\MhwSave.Core\Data\skillcaps.json";

var aliases = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["ＫＯ术"] = "击晕术",
    ["KO术"] = "击晕术",
    ["浑身"] = "精神抖擞",
    ["投射器装填"] = "投射器装填数提升",
};

var bonuses = new Dictionary<string, JsonNode>();
foreach (var b in JsonNode.Parse(File.ReadAllText(BonusPath))!["bonuses"]!.AsArray())
    bonuses[b!["name"]!.GetValue<string>()] = b;

var skillMax = new Dictionary<string, int>();
foreach (var s in JsonNode.Parse(File.ReadAllText(SkillPath))!.AsArray())
    skillMax[s!["name"]!.GetValue<string>()] = s["maxLevel"]!.GetValue<int>();

var caps = new Dictionary<string, List<(string Bonus, int Level, int Pieces)>>(StringComparer.Ordinal);
var unlockAll = new List<(string Bonus, int Level, int Pieces)>();
var errors = new List<string>();
var unknownNames = new SortedSet<string>(StringComparer.Ordinal);

var segRe = new Regex(@"^Lv(?<lv>\d+)\s+(?<who>.+?)·极意", RegexOptions.Compiled);

foreach (var kv in bonuses)
{
    string bonusName = kv.Key;
    var ranks = kv.Value["ranks"]!.AsArray();
    string desc = kv.Value["desc"]?.GetValue<string>() ?? "";
    if (desc.Length == 0) continue;

    var segs = desc.Split(" / ", StringSplitOptions.RemoveEmptyEntries)
                   .Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
    if (segs.Length != ranks.Count)
    {
        // 只对含「极意」的套装技能严格要求对齐，其余跳过
        if (!desc.Contains("极意")) continue;
        errors.Add($"{bonusName}: desc 分 {segs.Length} 段，ranks 有 {ranks.Count} 档");
        continue;
    }

    for (int i = 0; i < segs.Length; i++)
    {
        int pieces = ranks[i]!["pieces"]!.GetValue<int>();

        if (segs[i].Contains("所有技能等级上限"))
        {
            var m0 = Regex.Match(segs[i], @"^Lv(\d+)");
            int lv0 = m0.Success ? int.Parse(m0.Groups[1].Value) : ranks[i]!["level"]!.GetValue<int>();
            unlockAll.Add((bonusName, lv0, pieces));
            continue;
        }

        var m = segRe.Match(segs[i]);
        if (!m.Success) continue;

        int lv = int.Parse(m.Groups["lv"].Value);
        string raw = m.Groups["who"].Value.Trim();
        string skill = aliases.TryGetValue(raw, out var a) ? a : raw;

        if (!skillMax.ContainsKey(skill))
        {
            unknownNames.Add(skill);
            errors.Add($"{bonusName} Lv{lv}: 「{raw}」映射到「{skill}」不在 skills.json");
            continue;
        }
        if (!caps.TryGetValue(skill, out var list)) caps[skill] = list = new();
        list.Add((bonusName, lv, pieces));
    }
}

if (errors.Count > 0)
{
    foreach (var e in errors) Console.WriteLine("!! " + e);
    if (unknownNames.Count > 0) Console.WriteLine("未识别的技能名：" + string.Join("、", unknownNames));
    Console.WriteLine("有错误，不写文件。");
    return;
}

var skillsArr = new JsonArray();
foreach (var kv in caps.OrderBy(k => k.Key, StringComparer.Ordinal))
{
    int finalMax = skillMax[kv.Key];
    int baseMax = Math.Max(1, finalMax - 2);
    var arr = new JsonArray();
    foreach (var (bonus, level, pieces) in kv.Value.OrderBy(x => x.Level).ThenBy(x => x.Bonus, StringComparer.Ordinal))
        arr.Add(new JsonObject { ["bonus"] = bonus, ["level"] = level, ["pieces"] = pieces });

    skillsArr.Add(new JsonObject
    {
        ["name"] = kv.Key,
        ["baseMax"] = baseMax,
        ["finalMax"] = finalMax,
        ["unlocks"] = arr,
    });
    Console.WriteLine($"{kv.Key,-12} 基础 {baseMax} → 最终 {finalMax}  " +
        string.Join("；", kv.Value.Select(x => $"{x.Bonus} Lv{x.Level}（{x.Pieces} 件）")));
}

var unlockAllArr = new JsonArray();
foreach (var (bonus, level, pieces) in unlockAll)
{
    unlockAllArr.Add(new JsonObject { ["bonus"] = bonus, ["level"] = level, ["pieces"] = pieces });
    Console.WriteLine($"[全解放] {bonus} Lv{level}（{pieces} 件）");
}

var root = new JsonObject
{
    ["source"] = "规则来自 setbonus.json 各套装技能 desc 里的「〈技能〉·极意 解放上限」；基础上限 = skills.json maxLevel − 2（极意统一抬 2 级）",
    ["generated"] = DateTime.Now.ToString("yyyy-MM-dd"),
    ["unlockAll"] = unlockAllArr,
    ["skills"] = skillsArr,
};

var opt = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
File.WriteAllText(OutPath, root.ToJsonString(opt));
Console.WriteLine($"\n{skillsArr.Count} 个技能 / 全解放 {unlockAllArr.Count} 条 → {OutPath} {new FileInfo(OutPath).Length:N0} B");
