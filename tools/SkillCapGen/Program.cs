// 生成 skillcaps.json：哪些技能要靠套装技能才能突破等级上限（游戏里叫「极意」）。
//
// 数据来源与推导：
//   1) 规则清单不靠手敲 —— 从我们自己的 setbonus.json 里逐条解析 desc。
//      每个套装技能的 desc 是按档位排的句子，形如
//        「Lv2 挑战者·极意 解放挑战者技能的 等级上限。」
//      这里的 LvN 是「穿 N 件」（不是 rank.level）；按件数找到 ranks 里的对应档位，
//      记录真实的 rank.level 与 pieces。desc 各段顺序不一定与 ranks 顺序一致（碎龙之斗志是倒序）。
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
    if (!desc.Contains("极意")) continue;

    var segs = desc.Split(" / ", StringSplitOptions.RemoveEmptyEntries)
                   .Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
    if (segs.Length != ranks.Count)
    {
        errors.Add($"{bonusName}: desc 分 {segs.Length} 段，ranks 有 {ranks.Count} 档");
        continue;
    }

    for (int i = 0; i < segs.Length; i++)
    {
        // 只处理极意 / 全解放段落，其它段落（拔刀术、超越等）不参与规则提取。
        bool isUnlockAll = segs[i].Contains("所有技能等级上限");
        var m = segRe.Match(segs[i]);
        if (!isUnlockAll && !m.Success) continue;

        // 注意：这些段里的「LvN」是「穿 N 件」，不是档位等级。
        // 例如「碎龙之斗志」：Lv4 炮术·极意、Lv2 挑战者·极意，分别对应 4 件（档位 L2）和 2 件（档位 L1）。
        // 必须按件数找到对应 rank，再取 rank.level；不能按 desc 段落顺序去配 ranks[i]，
        // 因为 desc 顺序不一定和 ranks 顺序一致（碎龙之斗志就是倒序）。
        var mp = Regex.Match(segs[i], @"^Lv(?<pieces>\d+)");
        if (!mp.Success) continue;
        int pieces = int.Parse(mp.Groups["pieces"].Value);

        JsonNode rankNode = null;
        foreach (var r in ranks)
            if (r!["pieces"]!.GetValue<int>() == pieces) { rankNode = r; break; }
        if (rankNode == null)
        {
            errors.Add($"{bonusName}: desc 段「{segs[i]}」要求 {pieces} 件，但 ranks 里没有对应件数的档位");
            continue;
        }
        int rankLevel = rankNode["level"]!.GetValue<int>();

        if (isUnlockAll)
        {
            unlockAll.Add((bonusName, rankLevel, pieces));
            continue;
        }

        string raw = m.Groups["who"].Value.Trim();
        string skill = aliases.TryGetValue(raw, out var a) ? a : raw;

        if (!skillMax.ContainsKey(skill))
        {
            unknownNames.Add(skill);
            errors.Add($"{bonusName} {pieces}件: 「{raw}」映射到「{skill}」不在 skills.json");
            continue;
        }
        if (!caps.TryGetValue(skill, out var list)) caps[skill] = list = new();
        list.Add((bonusName, rankLevel, pieces));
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
    ["source"] = "规则来自 setbonus.json 各套装技能 desc 里的「〈技能〉·极意 解放上限」；desc 的 LvN 按穿 N 件匹配 ranks 档位，记录档位等级与件数；基础上限 = skills.json maxLevel − 2（极意统一抬 2 级）",
    ["generated"] = DateTime.Now.ToString("yyyy-MM-dd"),
    ["unlockAll"] = unlockAllArr,
    ["skills"] = skillsArr,
};

var opt = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
File.WriteAllText(OutPath, root.ToJsonString(opt));
Console.WriteLine($"\n{skillsArr.Count} 个技能 / 全解放 {unlockAllArr.Count} 条 → {OutPath} {new FileInfo(OutPath).Length:N0} B");
