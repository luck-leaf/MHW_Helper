using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

public sealed class ArmorPiece
{
    public string Name = "";
    public string Part = "";
    public string PartCn = "";
    public int Defense, DefenseMax, DefenseAug;
    public int Fire, Water, Thunder, Ice, Dragon;
    public List<int> SlotIcons = new();
    public List<int> Slots = new();
    public List<(int id, string name, int level)> Skills = new();
    public List<(string name, int qty)> Materials = new();
}

public sealed class ArmorSet
{
    public int Id; public string Name = ""; public string Slug = ""; public int Rarity;
    public List<ArmorPiece> Pieces = new();
}

public static class DataParser
{
    static readonly JsonSerializerOptions Opt = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    static string Txt(string h)
    {
        if (string.IsNullOrEmpty(h)) return "";
        h = Regex.Replace(h, @"<script[\s\S]*?</script>", " ");
        h = Regex.Replace(h, @"<br\s*/?>", " / ");
        h = Regex.Replace(h, @"<[^>]+>", " ");
        h = h.Replace("&dash;", "–").Replace("&nbsp;", " ").Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&#39;", "'");
        h = WebUtility.HtmlDecode(h);
        h = Regex.Replace(h, @"\s+", " ");
        return h.Trim();
    }

    static List<string> Cells(string rowHtml) =>
        Regex.Matches(rowHtml, @"<t[dh][^>]*>([\s\S]*?)</t[dh]>").Select(m => m.Groups[1].Value).ToList();

    static List<string> Rows(string html) =>
        Regex.Matches(html, @"<tr[^>]*>([\s\S]*?)</tr>", RegexOptions.IgnoreCase).Select(m => m.Groups[1].Value).ToList();

    static string Dec(string s) => Uri.UnescapeDataString(s);

    // poedb 武器名尾部用阿拉伯数字表示强化等级（1-6），游戏内为罗马数字
    static string Romanize(string name)
    {
        var m = Regex.Match(name, @"^(.*?)([1-6])$");
        if (!m.Success) return name;
        var head = m.Groups[1].Value;
        if (head.Length > 0 && char.IsDigit(head[^1])) return name;
        return head + (m.Groups[2].Value switch
        {
            "1" => "I", "2" => "II", "3" => "III", "4" => "IV", "5" => "V", _ => "VI"
        });
    }

    static (string part, string cn) PartOf(string cellHtml)
    {
        var m = Regex.Match(cellHtml, @"cmn_item00/(22[4-8])\.png");
        return m.Success
            ? m.Groups[1].Value switch
            {
                "224" => ("head", "头"),
                "225" => ("chest", "胸"),
                "226" => ("arms", "腕"),
                "227" => ("waist", "腰"),
                _ => ("legs", "腿")
            }
            : ("head", "头");
    }

    static int NumOf(string s)
    {
        var m = Regex.Match(Txt(s), @"-?\d+");
        return m.Success ? int.Parse(m.Value) : 0;
    }

    public static void Run(string cache, string outDir)
    {
        Directory.CreateDirectory(outDir);
        string Read(string f) => File.Exists(Path.Combine(cache, f)) ? File.ReadAllText(Path.Combine(cache, f), Encoding.UTF8) : "";

        // ---------- 武器类型（按导航文档顺序，双引号 href） ----------
        var anyHtml = Read("armors_01.html");
        var weaponTypes = new List<(string slug, string cn)>();
        foreach (Match m in Regex.Matches(anyHtml, "href=[\"']/chs/weapons/([a-z_]+)/12[\"']>([^<]+)</a>"))
        {
            var slug = m.Groups[1].Value; var cn = Txt(m.Groups[2].Value);
            if (!weaponTypes.Any(t => t.slug == slug)) weaponTypes.Add((slug, cn));
        }
        Console.WriteLine($"武器类型 {weaponTypes.Count}: " + string.Join(" ", weaponTypes.Select(t => t.slug + "=" + t.cn)));

        // ---------- 技能 ----------
        var skills = new List<object>();
        foreach (var row in Rows(Read("skills.html")))
        {
            var m = Regex.Match(row, @"/chs/skill/(\d+)/[^']+'>([^<]+)</a>");
            if (!m.Success) continue;
            var c = Cells(row); if (c.Count < 4) continue;
            int max = int.TryParse(Txt(c[3]), out var lv) ? lv : 0;
            skills.Add(new
            {
                id = int.Parse(m.Groups[1].Value),
                name = Txt(m.Groups[2].Value),
                slug = Dec(m.Groups[1].Value.Length > 0 ? Regex.Match(row, @"/chs/skill/\d+/([^']+)'").Groups[1].Value : ""),
                desc = Txt(c[2]),
                maxLevel = max,
                series = c.Count > 4 ? Txt(c[4]) : ""
            });
        }
        skills = skills.GroupBy(s => ((dynamic)s).id).Select(g => g.First()).ToList();
        Console.WriteLine($"技能 {skills.Count}");
        File.WriteAllText(Path.Combine(outDir, "skills.json"), JsonSerializer.Serialize(skills, Opt), Encoding.UTF8);

        // ---------- 防具套装目录 ----------
        var setInfo = new Dictionary<int, (string name, int rarity, string slug)>();
        for (int r = 1; r <= 12; r++)
            foreach (Match m in Regex.Matches(Read($"armors_{r:D2}.html"), @"/chs/armorset/(\d+)/([^']+)'>([^<]+)</a>"))
            {
                int id = int.Parse(m.Groups[1].Value);
                if (!setInfo.ContainsKey(id)) setInfo[id] = (Txt(m.Groups[3].Value), r, Dec(m.Groups[2].Value));
            }
        Console.WriteLine($"套装目录 {setInfo.Count}");

        // ---------- 防具件解析（含 α/β 同页区分、制作素材、外观套装） ----------
        var sets = new List<ArmorSet>();
        var layered = new List<object>();
        int skipped = 0;
        foreach (var kv in setInfo.OrderBy(k => k.Key))
        {
            var html = Read($"set_{kv.Key}.html");
            if (html.Length == 0) { skipped++; continue; }
            var set = new ArmorSet { Id = kv.Key, Name = kv.Value.name, Slug = kv.Value.slug, Rarity = kv.Value.rarity };
            var cands = new List<ArmorPiece>();
            var materials = new Dictionary<string, List<(string name, int qty)>>();
            var layerRows = new List<object>();

            foreach (var row in Rows(html))
            {
                var c = Cells(row);
                if (c.Count >= 9 && row.Contains($"/chs/armorset/{kv.Key}/"))
                {
                    var nm = Regex.Match(row, @"/chs/armorset/\d+/[^']+'>([^<]+)</a>");
                    if (!nm.Success) continue;
                    var name = Txt(nm.Groups[1].Value);
                    if (name.Length == 0) continue;
                    var (part, partCn) = PartOf(c[0]);
                    var dm = Regex.Match(Txt(c[2]), @"(\d+)\s*[–-]\s*(\d+)(?:\s*\((\d+)\))?");
                    int dBase = dm.Success ? int.Parse(dm.Groups[1].Value) : 0;
                    int dMax = dm.Success ? int.Parse(dm.Groups[2].Value) : dBase;
                    int dAug = dm.Success && dm.Groups[3].Success ? int.Parse(dm.Groups[3].Value) : dMax;
                    var p = new ArmorPiece
                    {
                        Name = name, Part = part, PartCn = partCn,
                        Defense = dBase, DefenseMax = dMax, DefenseAug = dAug,
                        Fire = NumOf(c[3]), Water = NumOf(c[4]), Thunder = NumOf(c[5]), Ice = NumOf(c[6]), Dragon = NumOf(c[7]),
                        SlotIcons = Regex.Matches(c[8], @"cmn_item00/(\d+)\.png").Select(x => int.Parse(x.Groups[1].Value)).ToList()
                    };
                    foreach (Match m in Regex.Matches(c[9], @"/chs/skill/(\d+)/[^']+'>([^<]+)</a>\s*(?:\+(\d+))?"))
                        p.Skills.Add((int.Parse(m.Groups[1].Value), Txt(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0));
                    cands.Add(p);
                }
                else if (c.Count == 2 && c[0].Contains($"/chs/armorset/{kv.Key}/"))
                {
                    var nm = Regex.Match(c[0], @"/chs/armorset/\d+/[^']+'>([^<]+)</a>");
                    if (!nm.Success) continue;
                    var name = Txt(nm.Groups[1].Value);
                    var list = new List<(string, int)>();
                    foreach (Match mi in Regex.Matches(c[1], @"/chs/item/\d+/[^']+'>([^<]+)</a>\s*x\s*(\d+)"))
                        list.Add((Txt(mi.Groups[1].Value), int.Parse(mi.Groups[2].Value)));
                    if (!materials.ContainsKey(name)) materials[name] = list;
                }
            }

            if (cands.Count > 0)
            {
                // 同页可能并列 α 与 β 两套（poedb 会把同系列两种并列）：选件名尾部与套装名尾部一致的
                var suffix = set.Name.Length >= 2 ? set.Name[^2..] : set.Name;
                var chosen = new Dictionary<string, ArmorPiece>();
                foreach (var p in cands)
                {
                    if (!chosen.TryGetValue(p.Part, out var cur)) { chosen[p.Part] = p; continue; }
                    if (p.Name.EndsWith(suffix) && !cur.Name.EndsWith(suffix)) chosen[p.Part] = p;
                }
                foreach (var p in chosen.Values.OrderBy(p => Array.IndexOf(new[] { "head", "chest", "arms", "waist", "legs" }, p.Part)))
                {
                    if (materials.TryGetValue(p.Name, out var mat)) p.Materials = mat;
                    set.Pieces.Add(p);
                }
                sets.Add(set);
            }
            else
            {
                // 外观/联名服装：只有名称 + 所需素材，无数值
                var lp = new List<object>();
                foreach (var kv2 in materials)
                    lp.Add(new { name = kv2.Key, partCn = Regex.Match(kv2.Key, "(头部|身体|腕部|腰部|腿部)").Groups[1].Value, materials = kv2.Value.Select(m => new { name = m.name, qty = m.qty }) });
                if (lp.Count > 0) layered.Add(new { id = kv.Key, name = set.Name, slug = set.Slug, rarity = set.Rarity, pieces = lp });
                else skipped++;
            }
        }
        Console.WriteLine($"套装解析 {sets.Count}，件数 {sets.Sum(s => s.Pieces.Count)}，外观套装 {layered.Count}，跳过 {skipped}");

        // ---------- 槽位图标 -> 等级：mhw-db 交叉投票 + 单调性校验 ----------
        var icon2level = new Dictionary<int, int>();
        var mhwPath = Path.Combine(Path.GetDirectoryName(cache)!, "mhwdb", "armor.json");
        if (File.Exists(mhwPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(mhwPath));
                var bySet = new Dictionary<string, Dictionary<string, int[]>>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in doc.RootElement.EnumerateArray())
                {
                    if (!e.TryGetProperty("armorSet", out var aset) || aset.ValueKind != JsonValueKind.Object) continue;
                    var sn = aset.GetProperty("name").GetString() ?? "";
                    var type = e.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
                    var ranks = new List<int>();
                    if (e.TryGetProperty("slots", out var sl) && sl.ValueKind == JsonValueKind.Array)
                        foreach (var s in sl.EnumerateArray())
                            ranks.Add(s.TryGetProperty("rank", out var rk) ? rk.GetInt32() : 0);
                    if (!bySet.TryGetValue(sn, out var d)) bySet[sn] = d = new(StringComparer.OrdinalIgnoreCase);
                    d[type] = ranks.ToArray();
                }
                string Norm(string s) => s.Replace("α", "Alpha").Replace("β", "Beta").Replace("γ", "Gamma")
                                          .Replace("＋", "+").Replace(" ", "").Replace("+", "Plus").ToLowerInvariant();
                var normMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var k in bySet.Keys) normMap[Norm(k)] = k;

                var votes = new Dictionary<int, Dictionary<int, int>>();
                int matched = 0;
                foreach (var set in sets)
                {
                    if (!normMap.TryGetValue(Norm(set.Slug), out var realKey)) continue;
                    var d = bySet[realKey]; matched++;
                    foreach (var p in set.Pieces)
                    {
                        if (!d.TryGetValue(p.Part, out var ranks)) continue;
                        if (p.SlotIcons.Count != ranks.Length) continue;
                        for (int k = 0; k < ranks.Length; k++)
                        {
                            if (!votes.TryGetValue(p.SlotIcons[k], out var dd)) votes[p.SlotIcons[k]] = dd = new();
                            dd[ranks[k]] = dd.GetValueOrDefault(ranks[k]) + 1;
                        }
                    }
                }
                Console.WriteLine($"槽位投票：套装名匹配 {matched}，图标 {votes.Count} 种");
                foreach (var kv in votes.OrderBy(k => k.Key))
                {
                    var best = kv.Value.OrderByDescending(x => x.Value).First();
                    int total = kv.Value.Values.Sum();
                    Console.WriteLine($"  icon {kv.Key} -> Lv{best.Key}  ({best.Value}/{total})  分布 {string.Join(",", kv.Value.Select(x => x.Key + ":" + x.Value))}");
                    if (best.Value * 10 >= total * 9) icon2level[kv.Key] = best.Key;
                }
            }
            catch (Exception ex) { Console.WriteLine("mhw-db 交叉失败: " + ex.Message); }
        }
        // 兜底：poedb 槽位图标号与槽等级单调对应（66→1 67→2 68→3 72→4），投票不足时采用
        foreach (var (icon, lvl) in new[] { (66, 1), (67, 2), (68, 3), (72, 4) })
            icon2level.TryAdd(icon, lvl);
        Console.WriteLine("槽位映射: " + string.Join(", ", icon2level.OrderBy(k => k.Key).Select(k => $"{k.Key}→Lv{k.Value}")));
        File.WriteAllText(Path.Combine(outDir, "slotmap.json"), JsonSerializer.Serialize(icon2level, Opt), Encoding.UTF8);

        foreach (var set in sets)
            foreach (var p in set.Pieces)
                p.Slots = p.SlotIcons.Select(i => icon2level.TryGetValue(i, out var l) ? l : 0).ToList();

        var armorOut = sets.Select(s => new
        {
            id = s.Id, name = s.Name, slug = s.Slug, rarity = s.Rarity,
            pieces = s.Pieces.Select(p => new
            {
                name = p.Name, part = p.Part, partCn = p.PartCn,
                defense = p.Defense, defenseMax = p.DefenseMax, defenseAug = p.DefenseAug,
                res = new { fire = p.Fire, water = p.Water, thunder = p.Thunder, ice = p.Ice, dragon = p.Dragon },
                slots = p.Slots,
                skills = p.Skills.Select(x => new { id = x.id, name = x.name, level = x.level }),
                materials = p.Materials.Select(m => new { name = m.name, qty = m.qty })
            })
        }).ToList();
        File.WriteAllText(Path.Combine(outDir, "armors.json"), JsonSerializer.Serialize(armorOut, Opt), Encoding.UTF8);
        Console.WriteLine($"armors.json 套装 {armorOut.Count} 件 {sets.Sum(s => s.Pieces.Count)}");
        File.WriteAllText(Path.Combine(outDir, "layered.json"), JsonSerializer.Serialize(layered, Opt), Encoding.UTF8);
        Console.WriteLine($"layered.json 套装 {layered.Count}");

        // ---------- 武器 ----------
        // 稀有度以 mhw-db 为权威（按英文名 slug 匹配），同一武器只保留一条
        var mhwRarity = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var mhwWPath = Path.Combine(Path.GetDirectoryName(cache)!, "mhwdb", "weapons.json");
        if (File.Exists(mhwWPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(mhwWPath));
                foreach (var e in doc.RootElement.EnumerateArray())
                {
                    if (!e.TryGetProperty("name", out var n)) continue;
                    var nm = n.GetString() ?? "";
                    var rar = e.TryGetProperty("rarity", out var rv) && rv.ValueKind == JsonValueKind.Number ? rv.GetInt32() : 0;
                    if (nm.Length > 0 && rar > 0) mhwRarity.TryAdd(nm, rar);
                }
                Console.WriteLine($"mhw-db 武器名 {mhwRarity.Count}");
            }
            catch (Exception ex) { Console.WriteLine("mhw-db 武器读取失败: " + ex.Message); }
        }

        var weapons = new List<object>();
        var seenWeapon = new HashSet<string>();
        int mhwHit = 0;
        foreach (var (wslugType, cn) in weaponTypes)
            for (int r = 1; r <= 12; r++)
            {
                var html = Read($"w_{wslugType}_{r:D2}.html");
                if (html.Length == 0) continue;
                foreach (var row in Rows(html))
                {
                    var m = Regex.Match(row, @"/chs/weapon/([^']+)'>([^<]+)</a>");
                    if (!m.Success) continue;
                    var c = Cells(row); if (c.Count < 6) continue;
                    var wslug = Dec(m.Groups[1].Value);
                    var name = Romanize(Txt(m.Groups[2].Value));
                    if (!seenWeapon.Add(wslug)) continue;
                    int atk = 0;
                    var am = Regex.Match(c[1], @"title='(\d+)'");
                    if (am.Success) atk = int.Parse(am.Groups[1].Value);
                    else atk = NumOf(c[1]);
                    string? elem = null; int elemVal = 0; string note = "";
                    var em = Regex.Match(c[2], @"title='(fire|water|thunder|ice|dragon|poison|sleep|paralysis|blast|stun)'");
                    if (em.Success) { elem = em.Groups[1].Value; elemVal = NumOf(c[2]); }
                    var noteTxt = Txt(c[2]);
                    foreach (Match nb in Regex.Matches(noteTxt, @"[^\d\s/,]{2,}"))
                    {
                        var w = nb.Value;
                        if (w is "fire" or "water" or "thunder" or "ice" or "dragon" or "poison" or "sleep" or "paralysis" or "blast" or "stun") continue;
                        note = note.Length == 0 ? w : note + " " + w;
                    }
                    int rarity = r;
                    if (mhwRarity.TryGetValue(wslug, out var rr)) { rarity = rr; mhwHit++; }
                    weapons.Add(new
                    {
                        name, slug = wslug, type = wslugType, typeCn = cn, rarity,
                        attack = atk, element = elem, elementValue = elemVal, note,
                        affinity = NumOf(c[3]), defense = NumOf(c[4]),
                        slots = Regex.Matches(c[5], @"cmn_item00/(\d+)\.png").Select(x => int.Parse(x.Groups[1].Value))
                                  .Select(i => icon2level.TryGetValue(i, out var l) ? l : 0).ToList()
                    });
                }
            }
        Console.WriteLine($"武器 {weapons.Count}（稀有度经 mhw-db 校准 {mhwHit} 条）");
        File.WriteAllText(Path.Combine(outDir, "weapons.json"), JsonSerializer.Serialize(weapons, Opt), Encoding.UTF8);

        // ---------- 护石 ----------
        var charms = new List<object>();
        foreach (var row in Rows(Read("charms.html")))
        {
            var m = Regex.Match(row, @"/chs/charm/([^']+)'>([^<]+)</a>");
            if (!m.Success) continue;
            var c = Cells(row);
            int rar = c.Count > 2 ? NumOf(c[2]) : 0;
            var sk = new List<object>();
            foreach (Match s in Regex.Matches(row, @"/chs/skill/(\d+)/[^']+'>([^<]+)</a>\s*Lv\s*(\d+)"))
                sk.Add(new { id = int.Parse(s.Groups[1].Value), name = Txt(s.Groups[2].Value), level = int.Parse(s.Groups[3].Value) });
            charms.Add(new { name = Txt(m.Groups[2].Value), slug = Dec(m.Groups[1].Value), rarity = rar, skills = sk });
        }
        Console.WriteLine($"护石 {charms.Count}");
        File.WriteAllText(Path.Combine(outDir, "charms.json"), JsonSerializer.Serialize(charms, Opt), Encoding.UTF8);

        // ---------- 地区 ----------
        var locs = new List<object>();
        var locSeen = new HashSet<int>();
        foreach (var row in Rows(Read("locations.html")))
        {
            var m = Regex.Match(row, @"/chs/location/(\d+)/([^']+)'>([^<]+)</a>");
            if (!m.Success) continue;
            int id = int.Parse(m.Groups[1].Value);
            if (!locSeen.Add(id)) continue;
            var html = Read($"loc_{id}.html");
            var camps = new List<string>();
            foreach (Match cm in Regex.Matches(html, @"<td>([^<>]{1,12}?营地)\((\d+)\)</td>"))
                camps.Add($"{cm.Groups[2].Value}区 {cm.Groups[1].Value}");
            var am = Regex.Match(html, @"<small>/(\d+)</small>");
            int areas = am.Success ? int.Parse(am.Groups[1].Value) : 0;
            locs.Add(new { id, name = Txt(m.Groups[3].Value), slug = Dec(m.Groups[2].Value), areas, camps });
        }
        Console.WriteLine($"地区 {locs.Count}");
        File.WriteAllText(Path.Combine(outDir, "locations.json"), JsonSerializer.Serialize(locs, Opt), Encoding.UTF8);

        // ---------- 怪物 ----------
        var monsters = new List<object>();
        var listSrc = new[] { ("monsters_large.html", "large"), ("monsters_small.html", "small"), ("monsters_guiding_lands.html", "guiding") };
        var monSeen = new HashSet<int>();
        string[] resKeys = { "fire", "water", "thunder", "ice", "dragon", "poison", "sleep", "paralysis", "blast", "stun" };
        foreach (var (file, sizeTag) in listSrc)
        {
            foreach (var row in Rows(Read(file)))
            {
                var m = Regex.Match(row, @"/chs/monster/(\d+)/([^']+)'>([^<]+)</a>");
                if (!m.Success) continue;
                int id = int.Parse(m.Groups[1].Value);
                if (!monSeen.Add(id)) continue;
                var name = Txt(m.Groups[3].Value);
                var c = Cells(row).Select(Txt).ToList();
                var nums = c.Where(x => Regex.IsMatch(x, @"^-?\d+$")).Select(int.Parse).ToList();
                var res = new Dictionary<string, int>();
                for (int i = 0; i < resKeys.Length && i < nums.Count; i++) res[resKeys[i]] = nums[i];
                var species = c.FirstOrDefault(x => Regex.IsMatch(x, @"种$")) ?? "";

                var html = Read($"mon_{id}.html");
                string danger = "", captureRate = "", baseHp = "", notes = "", tips = "";
                var habitats = new List<object>();
                var ranks = new List<object>();
                var monParts = new List<string>();
                if (html.Length > 0)
                {
                    // 详情页 key-value 行没有闭合 </tr>，直接按 th/td 配对
                    foreach (Match t in Regex.Matches(html, @"<th[^>]*>([\s\S]*?)</th>\s*<td[^>]*>([\s\S]*?)</td>"))
                    {
                        var k = Txt(t.Groups[1].Value); var v = Txt(t.Groups[2].Value);
                        switch (k)
                        {
                            case "危险度": danger = v; break;
                            case "捕获%s": captureRate = v; break;
                            case "Base HP": baseHp = v; break;
                            case "生态信息": species = v; break;
                            case "调查员的笔记": notes = v; break;
                            case "对狩猎有用的信息": tips = v; break;
                            case "主要栖息地":
                                foreach (Match h in Regex.Matches(t.Groups[2].Value, @"/chs/location/(\d+)/[^']+'>([^<]+)</a>"))
                                    habitats.Add(new { id = int.Parse(h.Groups[1].Value), name = Txt(h.Groups[2].Value) });
                                break;
                        }
                    }
                    var hpTable = Regex.Matches(html, @"<table[\s\S]*?</table>").FirstOrDefault(t => t.Value.Contains("Low Rank") && t.Value.Contains("HP"));
                    if (hpTable != null)
                        foreach (var hpRow in Rows(hpTable.Value))
                        {
                            foreach (var cellRaw in Cells(hpRow))
                            {
                                var cell = Txt(cellRaw);
                                var hp = Regex.Match(cell, @"^(.*?)\s*(?:/\s*)?HP\s*([\d,]+)$");
                                if (hp.Success)
                                {
                                    var label = hp.Groups[1].Value.Trim();
                                    if (label.Length > 0)
                                        ranks.Add(new { label, hp = int.Parse(hp.Groups[2].Value.Replace(",", "")) });
                                }
                            }
                        }
                    // 部位：只从"肉质/部位倍率"表（含 mount 行）里取部位标签，避免笔记正文噪声
                    foreach (Match tab in Regex.Matches(html, @"<table[\s\S]*?</table>"))
                    {
                        if (!tab.Value.Contains("mount")) continue;
                        foreach (var partRow in Rows(tab.Value))
                            foreach (var cellRaw in Cells(partRow))
                            {
                                var v = Txt(cellRaw);
                                if (v.Length is < 1 or > 4) continue;
                                if (!Regex.IsMatch(v, @"^[\u4e00-\u9fff][\u4e00-\u9fffー]{0,3}$")) continue;
                                if (v.IndexOfAny(new[] { '的', '和', '了', '在' }) >= 0) continue;
                                if (!monParts.Contains(v) && monParts.Count < 24) monParts.Add(v);
                            }
                    }
                }
                monsters.Add(new
                {
                    id, name, slug = Dec(m.Groups[2].Value), size = sizeTag, species,
                    danger, captureRate, baseHp, res, ranks, habitats, parts = monParts, notes, tips
                });
            }
        }
        Console.WriteLine($"怪物 {monsters.Count}");
        File.WriteAllText(Path.Combine(outDir, "monsters.json"), JsonSerializer.Serialize(monsters, Opt), Encoding.UTF8);

        foreach (var f in Directory.GetFiles(outDir, "*.json").OrderBy(f => f))
            Console.WriteLine($"{Path.GetFileName(f),-20} {new FileInfo(f).Length,10:N0} B");
    }
}
