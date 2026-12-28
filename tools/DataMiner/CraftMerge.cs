using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

// 用 System.Text.Json 重建 Data/weapons.json 与 Data/charms.json。
// 背景：PowerShell 的 ConvertTo-Json 会把空数组写成 null、把单元素数组写成对象，
// 导致 MhwSave.Core 反序列化到 List<MaterialDto> 时抛错。这里改为强类型/节点级写入。
internal static class CraftMerge
{
    private static readonly JsonSerializerOptions Out = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void Run(string repo)
    {
        var cache = Path.Combine(repo, "_cache");
        var data = Path.Combine(repo, "src", "MhwSave.Core", "Data");

        BuildWeapons(Path.Combine(cache, "backup", "weapons.json"),
                     Path.Combine(cache, "weapons_full.json"),
                     Path.Combine(data, "weapons.json"));

        NormalizeArrays(Path.Combine(data, "charms.json"));
        NormalizeArrays(Path.Combine(data, "armors.json"));
        NormalizeArrays(Path.Combine(data, "weapons.json"));
    }

    private static void BuildWeapons(string backupPath, string fullPath, string outPath)
    {
        var baseArr = JsonNode.Parse(File.ReadAllText(backupPath))!.AsArray();
        var fullArr = JsonNode.Parse(File.ReadAllText(fullPath))!.AsArray();

        var bySlug = new Dictionary<string, JsonNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in fullArr)
            if (n is JsonObject o && o["slug"]?.GetValue<string>() is { Length: > 0 } s)
                bySlug[s] = o;

        int hit = 0, withMat = 0, withUnlock = 0, nonCraft = 0;
        foreach (var node in baseArr)
        {
            var w = node!.AsObject();
            var slug = w["slug"]?.GetValue<string>() ?? "";
            var craftable = false;
            var pred = "";
            var unlock = "";
            var cost = 0;
            var mats = new JsonArray();
            var upMats = new JsonArray();

            if (bySlug.TryGetValue(slug, out var f))
            {
                hit++;
                pred = RomeSuffix(f["pred"]?.GetValue<string>() ?? "");
                unlock = f["unlock"]?.GetValue<string>() ?? "";
                cost = f["cost"]?.GetValue<int>() ?? 0;
                var mode = f["mode"]?.GetValue<string>() ?? "";
                if (f["mats"] is JsonArray ma)
                {
                    foreach (var m in ma)
                    {
                        var mo = m!.AsObject();
                        var item = new JsonObject
                        {
                            ["name"] = mo["name"]?.GetValue<string>() ?? "",
                            ["qty"] = mo["qty"]?.GetValue<int>() ?? 1,
                        };
                        if (mode == "强化") upMats.Add(item); else mats.Add(item);
                    }
                }

                // 材料本身带 (Unlock) 标记时，把「需先解锁的素材」补进解锁条件里
                if (unlock.Length == 0 && f["unlockMats"] is JsonArray um && um.Count > 0)
                {
                    var names = um.Select(x => x?.GetValue<string>() ?? "")
                        .Where(x => x.Length > 0)
                        .Distinct()
                        .ToList();
                    if (names.Count > 0) unlock = "素材需解锁：" + string.Join("、", names);
                }

                craftable = mats.Count > 0 || upMats.Count > 0;
            }

            if (mats.Count > 0) withMat++;
            if (unlock.Length > 0) withUnlock++;
            if (!craftable) nonCraft++;

            w["craftable"] = craftable;
            w["predecessor"] = pred;
            w["materials"] = mats;
            w["upgradeMaterials"] = upMats;
            w["unlock"] = unlock;
            w["cost"] = cost;
        }

        File.WriteAllText(outPath, baseArr.ToJsonString(Out));
        Console.WriteLine($"weapons: total={baseArr.Count} fromPoe={hit} withMaterial={withMat} withUnlock={withUnlock} nonCraftable={nonCraft}");
    }

    // 前置武器名在 poedb 页面里用阿拉伯数字（「巨剑1」），项目内用罗马数字（「巨剑I」）
    private static readonly string[] Roman =
        ["", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII", "XIII", "XIV", "XV", "XVI"];

    private static string RomeSuffix(string name)
    {
        if (name.Length == 0) return name;
        var m = System.Text.RegularExpressions.Regex.Match(name, @"^(.*?)(\d+)$");
        if (!m.Success) return name;
        if (!int.TryParse(m.Groups[2].Value, out var n) || n < 1 || n >= Roman.Length) return name;
        return m.Groups[1].Value + Roman[n];
    }

    // 把数组字段里的 null / 单对象 / 缺失统一成 []
    private static void NormalizeArrays(string path)
    {
        if (!File.Exists(path)) return;
        JsonNode? root;
        try { root = JsonNode.Parse(File.ReadAllText(path)); }
        catch (Exception ex) { Console.WriteLine($"SKIP {Path.GetFileName(path)}: {ex.Message}"); return; }
        if (root is not JsonArray arr) return;

        string[] keys = ["materials", "upgradeMaterials", "unlockMaterials", "slots", "skills", "pieces", "parts"];
        int fixedCount = 0;

        foreach (var node in arr)
        {
            if (node is not JsonObject o) continue;
            foreach (var k in keys)
            {
                if (!o.TryGetPropertyValue(k, out var v)) continue;
                if (v is JsonArray) continue;
                var repl = new JsonArray();
                if (v is JsonObject single) repl.Add(single.DeepClone());
                o[k] = repl;
                fixedCount++;
            }
        }

        if (fixedCount > 0)
        {
            File.WriteAllText(path, arr.ToJsonString(Out));
            Console.WriteLine($"normalize {Path.GetFileName(path)}: fixed={fixedCount}");
        }
    }
}
