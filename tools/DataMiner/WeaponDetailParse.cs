using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

// 重新解析 _cache/poedb_weapons/*.txt（poedb 武器详情页的纯文本化结果），
// 只取「Crafting」区块里属于该武器自己的那一段，产出 _cache/weapons_full.json。
//
// 页面里的区块长这样（已去掉 HTML 标签、逐行 trim）：
//   Crafting
//   /2                ← 区块内条目计数，忽略
//   Type
//   Component
//   铬钢镰枪2          ← 只有「强化」武器才有前置武器名
//   强化               ← 或 Create（可直接制作）
//   32000             ← 费用
//   黑狼鸟的厚鳞
//   x 3
//   太古龙骨
//   x 3 (Unlock)      ← 这份材料需要先解锁
//   Unlock:
//   黑狼鸟
//   Upgrade to        ← 停止：后面是升级到的武器 / 自定义强化 / 素材衍生表
//
// 老脚本没有在「自定义强化」「扩充自定义栏」处停，把几十条强化素材都收了进来，
// 于是出现 98 / 99 条材料的假数据，这里一并修掉。
internal static class WeaponDetailParse
{
    public static void Run(string repo)
    {
        var dir = Path.Combine(repo, "_cache", "poedb_weapons");
        var data = Path.Combine(repo, "src", "MhwSave.Core", "Data");
        var weapons = JsonNode.Parse(File.ReadAllText(Path.Combine(data, "weapons.json")))!.AsArray();

        var slugs = weapons
            .Select(w => w?["slug"]?.GetValue<string>() ?? "")
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var result = new JsonArray();
        int noPage = 0, noCraft = 0, craft = 0, upgrade = 0, withUnlock = 0, totMat = 0, maxMat = 0;
        string maxMatSlug = "";

        foreach (var slug in slugs)
        {
            var file = Path.Combine(dir, Safe(slug) + ".txt");
            if (!File.Exists(file))
            {
                noPage++;
                continue;
            }

            var lines = File.ReadAllLines(file).Select(l => l.Trim()).ToArray();
            var rec = Parse(slug, lines);
            if (rec is null)
            {
                noCraft++;
                continue;
            }

            var mode = rec["mode"]!.GetValue<string>();
            if (mode == "Create") craft++;
            else if (mode == "强化") upgrade++;

            var unlock = rec["unlock"]!.GetValue<string>();
            if (unlock.Length > 0) withUnlock++;

            int n = rec["mats"]!.AsArray().Count;
            totMat += n;
            if (n > maxMat) { maxMat = n; maxMatSlug = slug; }

            result.Add(rec);
        }

        var outPath = Path.Combine(repo, "_cache", "weapons_full.json");
        File.WriteAllText(outPath, result.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = false,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }));

        Console.WriteLine($"weapondetail: slugs={slugs.Count} 无页面={noPage} 无制作区块={noCraft}");
        Console.WriteLine($"  制作={craft} 强化={upgrade} 有解锁条件={withUnlock} 材料合计={totMat} 最多={maxMat}（{maxMatSlug}）");
        Console.WriteLine($"  输出 {outPath}");
    }

    private static string Safe(string slug) => Regex.Replace(slug, @"[^A-Za-z0-9\.\-\+]", "_");

    private static bool IsStop(string l) =>
        l is "Upgrade to" or "Name" or "自定义强化" or "扩充自定义栏" or "Language" or "Search" or "Create" or "强化"
        || l.EndsWith("衍生", StringComparison.Ordinal)
        || Regex.IsMatch(l, @"^(CN|TW|US|JA|KR|RU|DE|FR|IT|PL|PO|AR)\b");

    private static JsonObject? Parse(string slug, string[] lines)
    {
        int ci = Array.IndexOf(lines, "Crafting");
        if (ci < 0) return null;

        var i = ci + 1;
        if (i < lines.Length && lines[i].StartsWith('/')) i++;
        while (i < lines.Length && (lines[i] == "Type" || lines[i] == "Component")) i++;

        var mode = "";
        var pred = "";
        var unlock = "";
        var cost = 0;
        var mats = new JsonArray();
        var unlockMats = new List<string>();

        // 只有「强化」类武器在模式前多一行前置武器名
        if (i < lines.Length && lines[i] != "Create" && lines[i] != "强化" && !IsStop(lines[i]))
        {
            pred = lines[i];
            i++;
        }

        if (i < lines.Length && (lines[i] == "Create" || lines[i] == "强化"))
        {
            mode = lines[i];
            i++;
        }

        var pending = "";
        var limit = Math.Min(lines.Length, ci + 120);
        for (; i < limit; i++)
        {
            var l = lines[i];
            if (IsStop(l)) break;

            if (l == "Unlock:")
            {
                // 「Unlock:」下面通常只有一行（怪物名或素材名），但偶尔会跟出页面内部标记，
                // 例如「PBG」「/8」这种，必须滤掉，否则条件列会出现「灭尽龙、PGC、/7」。
                // 注意：收满之后不能越过下一段的「强化/Create」行，否则会把派生阶段的材料也吞进来。
                var parts = new List<string>();
                var k = i + 1;
                while (k < limit && parts.Count < 1)
                {
                    var u = lines[k];
                    if (IsStop(u) || Regex.IsMatch(u, @"^x\s*\d+")) break;
                    if (Regex.IsMatch(u, @"^/\d+$") || Regex.IsMatch(u, @"^P[A-Z]{1,3}[A-Z0-9]?$"))
                    {
                        k++;
                        continue;
                    }

                    parts.Add(u);
                    k++;
                }

                if (parts.Count > 0) unlock = string.Join("、", parts);
                i = k - 1;
                continue;
            }

            var m = Regex.Match(l, @"^x\s*(\d+)(\s*\(Unlock\))?$");
            if (m.Success)
            {
                if (pending.Length > 0)
                {
                    var needUnlock = m.Groups[2].Success;
                    mats.Add(new JsonObject
                    {
                        ["name"] = pending,
                        ["qty"] = int.Parse(m.Groups[1].Value),
                        ["needUnlock"] = needUnlock,
                    });
                    if (needUnlock) unlockMats.Add(pending);
                    pending = "";
                }

                continue;
            }

            if (Regex.IsMatch(l, @"^\d+$"))
            {
                int.TryParse(l, out cost);
                continue;
            }

            pending = l;
        }

        if (mode.Length == 0 && mats.Count == 0) return null;

        var unlockArr = new JsonArray();
        foreach (var u in unlockMats.Distinct()) unlockArr.Add(u);

        return new JsonObject
        {
            ["slug"] = slug,
            ["mode"] = mode.Length == 0 ? "制作" : mode,
            ["cost"] = cost,
            ["pred"] = pred,
            ["unlock"] = unlock,
            ["unlockMats"] = unlockArr,
            ["mats"] = mats,
        };
    }
}
