// 从 mhdatalab 的 armor.json 抽两样东西，写进我们的 armor_meta.json：
//   1) 每件防具的说明文 description（我们库里一直没有）
//   2) 每套防具的解锁条件 unlockConditions（结构 [[条件…],[条件…]]，外层 AND 内层 OR）
// 匹配靠 setId + 部位，因为件名的命名体系两边不一致（我们带 α/β 后缀与旧译名）。
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

const string MhdPath = @"C:\Users\Master\AppData\Local\Temp\mhdl3\armor.json";
const string LocalPath = @"E:\Project\MHW_Helper\src\MhwSave.Core\Data\armors.json";
const string OutPath = @"E:\Project\MHW_Helper\src\MhwSave.Core\Data\armor_meta.json";

if (!File.Exists(MhdPath)) { Console.WriteLine($"缺 mhd 源文件：{MhdPath}"); return; }

var localRoot = JsonNode.Parse(File.ReadAllText(LocalPath))!.AsArray();
var localSets = new Dictionary<int, JsonNode>();
foreach (var n in localRoot) localSets[n!["id"]!.GetValue<int>()] = n;

var pieceDesc = new Dictionary<string, string>();
var setUnlock = new Dictionary<string, List<string>>();
var flagIds = new SortedDictionary<int, int>();
int setsMatched = 0, setsMissing = 0, descCount = 0, unlockSets = 0;

using (var doc = JsonDocument.Parse(File.ReadAllBytes(MhdPath)))
{
    foreach (var set in doc.RootElement.EnumerateArray())
    {
        int setId = set.GetProperty("id").GetInt32();
        if (!localSets.TryGetValue(setId, out var localSet)) { setsMissing++; continue; }
        setsMatched++;

        // 部位 → 我们库里的件名（同一套同部位香港只有一件，α/β 各自成套）
        var byPart = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in localSet["pieces"]!.AsArray())
            byPart[p!["part"]!.GetValue<string>()] = p["name"]!.GetValue<string>();

        foreach (var pc in set.GetProperty("pieces").EnumerateArray())
        {
            string part = NormPart(pc.GetProperty("partType").GetString());
            if (!byPart.TryGetValue(part, out var localName)) continue;
            if (!pc.TryGetProperty("description", out var d)) continue;
            string desc = Norm(d.GetString());
            if (desc.Length == 0) continue;
            pieceDesc[$"{setId}|{localName}"] = desc;
            descCount++;
        }

        if (set.TryGetProperty("unlockConditions", out var conds) && conds.ValueKind == JsonValueKind.Array)
        {
            var lines = new List<string>();
            foreach (var andGroup in conds.EnumerateArray())
            {
                if (andGroup.ValueKind != JsonValueKind.Array) continue;
                var ors = new List<string>();
                foreach (var c in andGroup.EnumerateArray())
                {
                    string t = CondText(c, flagIds);
                    if (t.Length > 0 && !ors.Contains(t)) ors.Add(t);
                }
                if (ors.Count > 0) lines.Add(string.Join(" 或 ", ors));
            }
            if (lines.Count > 0) { setUnlock[setId.ToString()] = lines; unlockSets++; }
        }
    }
}

var outObj = new JsonObject
{
    ["source"] = "mhdatalab.com/db/world/equipment/armor.json（站点声明数据开源可自由取用）；说明文与解锁条件按 setId + 部位匹配本地防具",
    ["generated"] = DateTime.Now.ToString("yyyy-MM-dd"),
    ["pieceDesc"] = new JsonObject(pieceDesc.OrderBy(k => k.Key, StringComparer.Ordinal)
        .Select(k => KeyValuePair.Create(k.Key, (JsonNode)JsonValue.Create(k.Value)))),
    ["setUnlock"] = new JsonObject(setUnlock.OrderBy(k => int.Parse(k.Key))
        .Select(k => KeyValuePair.Create(k.Key, (JsonNode)new JsonArray(k.Value.Select(v => (JsonNode)JsonValue.Create(v)).ToArray())))),
};

var opt = new JsonSerializerOptions { WriteIndented = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
File.WriteAllText(OutPath, outObj.ToJsonString(opt));

Console.WriteLine($"防具说明 {descCount} 件");
Console.WriteLine($"套装解锁条件 {unlockSets} 套");
Console.WriteLine($"套装匹配 {setsMatched} / 本地独有 {setsMissing}");
Console.WriteLine($"flag 标记分布：{string.Join(", ", flagIds.Select(k => $"id{k.Key}×{k.Value}"))}");
Console.WriteLine($"输出 {OutPath} {new FileInfo(OutPath).Length:N0} B");

static string NormPart(string t) => t switch
{
    "head" => "head",
    "chest" => "chest",
    "arm" => "arms",
    "waist" => "waist",
    "leg" => "legs",
    _ => t,
};

static string Norm(string s) => (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();

static string CondText(JsonElement c, SortedDictionary<int, int> flagIds)
{
    string kind = c.TryGetProperty("kind", out var t) ? t.GetString() : "";
    if (kind == "all-materials") return "素材齐全";
    if (kind == "monster")
        return "讨伐过" + Norm(c.TryGetProperty("name", out var mn) ? mn.GetString() : "");
    if (kind == "item")
        return "拿到过" + Norm(c.TryGetProperty("name", out var inm) ? inm.GetString() : "");
    if (kind == "flag")
    {
        int id = c.TryGetProperty("flagId", out var f) ? f.GetInt32() : 0;
        flagIds[id] = flagIds.TryGetValue(id, out int cnt) ? cnt + 1 : 1;
        return $"剧情标记 {id}（活动开放）";
    }
    return "";
}
