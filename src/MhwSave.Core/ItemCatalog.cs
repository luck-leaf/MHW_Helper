using System.Text.Json;

namespace MhwSave.Core;

/// <summary>
/// 素材（道具）详情库里的一条获取途径。
/// 数据来自 kiranico 物品页的 Where to find 三张表 + 随从探险队一行，
/// 由 tools/kiranico_items.ps1 抓成紧凑数组存进 Data/materials.json。
/// </summary>
public sealed class ItemDropDto
{
    /// <summary>gather 采集点 / monster 怪物调查报酬 / quest 任务报酬 / tailrider 随从探险队。</summary>
    public string Kind { get; init; } = "";
    /// <summary>上下位：下位 / 上位 / 大师（MR），任务行为空。</summary>
    public string Rank { get; init; } = "";
    /// <summary>地点名、怪物名或任务名。</summary>
    public string Name { get; init; } = "";
    /// <summary>采集类型（矿脉／矿脉增殖中／骨塚…）或报酬档位（Investigation Reward (Silver)…）。</summary>
    public string Mode { get; init; } = "";
    public int Count { get; init; }
    public int Rate { get; init; }
}

/// <summary>这件素材被哪件装备需要。</summary>
public sealed class ItemUseDto
{
    /// <summary>weapon / armor / charm。</summary>
    public string Kind { get; init; } = "";
    public string Name { get; init; } = "";
    public int Count { get; init; }
}

/// <summary>同一地点（或同一怪物）下的多条获取途径合并成一行，详情页按这个显示。</summary>
public sealed class ItemDropGroup
{
    public string Rank { get; init; } = "";
    public string Name { get; init; } = "";
    public List<ItemDropDto> Rows { get; init; } = new();

    /// <summary>「上位 · 古代树森林」。</summary>
    public string Title => string.IsNullOrEmpty(Rank) ? Name : $"{Rank} · {Name}";

    /// <summary>采集类型去重后的说明，如「矿脉 / 矿脉增殖中」。</summary>
    public string ModeText
    {
        get
        {
            var modes = Rows.Select(r => r.Mode).Where(m => m.Length > 0).Distinct().ToList();
            return modes.Count == 0 ? "" : string.Join(" / ", modes);
        }
    }

    public int BestRate => Rows.Count == 0 ? 0 : Rows.Max(r => r.Rate);

    /// <summary>「×1 · 21%」，数量或概率有区间时用 ×1~×2 / 4%~90%。</summary>
    public string RateText
    {
        get
        {
            if (Rows.Count == 0) return "";
            int minC = Rows.Min(r => r.Count), maxC = Rows.Max(r => r.Count);
            int minR = Rows.Min(r => r.Rate), maxR = Rows.Max(r => r.Rate);
            string c = minC == maxC ? $"×{minC}" : $"×{minC}~×{maxC}";
            string p = minR == maxR ? $"{minR}%" : $"{minR}%~{maxR}%";
            return $"{c} · {p}";
        }
    }
}

/// <summary>
/// 素材（道具）条目。字段来自 kiranico 物品页：说明文、稀有度、最大持有、买卖价，
/// 加上「获取途径」和「用于制作」两张关系表——这两张是原库里完全没有的信息。
/// </summary>
public sealed class ItemDto
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Desc { get; init; } = "";
    public int Rarity { get; init; }
    public int MaxCarry { get; init; }
    public int Buy { get; init; }
    public int Sell { get; init; }
    public List<ItemDropDto> Drops { get; init; } = new();
    public List<ItemUseDto> Uses { get; init; } = new();

    public string RarityText => Rarity <= 0 ? "—" : $"R{Rarity}";
    public string MaxText => MaxCarry <= 0 ? "—" : $"×{MaxCarry}";
    public string BuyText => Buy <= 0 ? "—" : $"{Buy:N0}z";
    public string SellText => Sell <= 0 ? "—" : $"{Sell:N0}z";

    public int GatherCount => Drops.Count(d => d.Kind == "gather");
    public int MonsterCount => Drops.Count(d => d.Kind == "monster");
    public int QuestCount => Drops.Count(d => d.Kind == "quest");
    public int TailCount => Drops.Count(d => d.Kind == "tailrider");

    public int WeaponUseCount => Uses.Count(u => u.Kind == "weapon");
    public int ArmorUseCount => Uses.Count(u => u.Kind == "armor");
    public int CharmUseCount => Uses.Count(u => u.Kind == "charm");

    /// <summary>列表「获取」列用：采集 21 · 怪物 1 · 任务 34。</summary>
    public string SourceText
    {
        get
        {
            var parts = new List<string>();
            if (GatherCount > 0) parts.Add($"采集 {GatherCount}");
            if (MonsterCount > 0) parts.Add($"怪物 {MonsterCount}");
            if (QuestCount > 0) parts.Add($"任务 {QuestCount}");
            if (TailCount > 0) parts.Add($"随从 {TailCount}");
            return parts.Count == 0 ? "—" : string.Join(" · ", parts);
        }
    }

    /// <summary>列表「用途」列用：武器 47 · 防具 34。</summary>
    public string UseText
    {
        get
        {
            var parts = new List<string>();
            if (WeaponUseCount > 0) parts.Add($"武器 {WeaponUseCount}");
            if (ArmorUseCount > 0) parts.Add($"防具 {ArmorUseCount}");
            if (CharmUseCount > 0) parts.Add($"护石 {CharmUseCount}");
            return parts.Count == 0 ? "—" : string.Join(" · ", parts);
        }
    }

    /// <summary>用途合计（排序用）。</summary>
    public int UseCount => Uses.Count;

    /// <summary>主要来源类别，供筛选器用：gather / monster / quest / tailrider / none。</summary>
    public string PrimarySource
    {
        get
        {
            if (GatherCount >= MonsterCount && GatherCount >= QuestCount && GatherCount > 0) return "gather";
            if (MonsterCount >= QuestCount && MonsterCount > 0) return "monster";
            if (QuestCount > 0) return "quest";
            if (TailCount > 0) return "tailrider";
            return "none";
        }
    }

    // ---------- 详情页用的聚合视图（一次算好，避免每次打开都重新分组） ----------

    public IReadOnlyList<ItemDropGroup> GatherGroups => _gather ??= Group("gather");
    public IReadOnlyList<ItemDropGroup> MonsterGroups => _monster ??= Group("monster");
    public IReadOnlyList<ItemDropGroup> QuestGroups => _quest ??= Group("quest");
    public IReadOnlyList<ItemDropGroup> TailGroups => _tail ??= Group("tailrider");

    private IReadOnlyList<ItemDropGroup>? _gather, _monster, _quest, _tail;

    private IReadOnlyList<ItemDropGroup> Group(string kind) =>
        Drops.Where(d => d.Kind == kind)
             .GroupBy(d => (d.Rank, d.Name))
             .Select(g => new ItemDropGroup { Rank = g.Key.Rank, Name = g.Key.Name, Rows = g.ToList() })
             .OrderByDescending(g => g.BestRate)
             .ThenBy(g => g.Name, StringComparer.Ordinal)
             .ToList();

    public IReadOnlyList<ItemUseDto> WeaponUses => Uses.Where(u => u.Kind == "weapon").OrderByDescending(u => u.Count).ToList();
    public IReadOnlyList<ItemUseDto> ArmorUses => Uses.Where(u => u.Kind == "armor").OrderByDescending(u => u.Count).ToList();
    public IReadOnlyList<ItemUseDto> CharmUses => Uses.Where(u => u.Kind == "charm").OrderByDescending(u => u.Count).ToList();

    /// <summary>搜索命中范围：名称 + 说明 + 产出/需要它的装备名。</summary>
    private string? _searchBlob;
    public string SearchBlob => _searchBlob ??= string.Join(" ",
        Name, Desc,
        string.Join(" ", Uses.Select(u => u.Name)),
        string.Join(" ", Drops.Select(d => d.Name).Distinct()));
}

/// <summary>
/// 读写 Data/materials.json。文件是紧凑数组（体积优先）：
/// 每条 [id, name, desc, rarity, maxCarry, buy, sell, drops[], uses[]]，
/// drops 行 [kind, rank, name, mode, count, rate]，uses 行 [kind, name, count]。
/// </summary>
public static class ItemCatalog
{
    public static List<ItemDto> Read(Stream stream)
    {
        using var doc = JsonDocument.Parse(stream);
        var list = new List<ItemDto>(1200);
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var a = e.EnumerateArray().ToArray();
            if (a.Length < 7) continue;

            var drops = new List<ItemDropDto>();
            if (a.Length > 7)
            {
                foreach (var d in a[7].EnumerateArray())
                {
                    var da = d.EnumerateArray().ToArray();
                    if (da.Length < 6) continue;
                    drops.Add(new ItemDropDto
                    {
                        Kind = KindName(da[0].GetString()),
                        Rank = da[1].GetString() ?? "",
                        Name = da[2].GetString() ?? "",
                        Mode = da[3].GetString() ?? "",
                        Count = da[4].GetInt32(),
                        Rate = da[5].GetInt32(),
                    });
                }
            }

            var uses = new List<ItemUseDto>();
            if (a.Length > 8)
            {
                foreach (var u in a[8].EnumerateArray())
                {
                    var ua = u.EnumerateArray().ToArray();
                    if (ua.Length < 3) continue;
                    uses.Add(new ItemUseDto
                    {
                        Kind = UseName(ua[0].GetString()),
                        Name = ua[1].GetString() ?? "",
                        Count = ua[2].GetInt32(),
                    });
                }
            }

            list.Add(new ItemDto
            {
                Id = a[0].GetString() ?? "",
                Name = a[1].GetString() ?? "",
                Desc = a[2].GetString() ?? "",
                Rarity = a[3].GetInt32(),
                MaxCarry = a[4].GetInt32(),
                Buy = a[5].GetInt32(),
                Sell = a[6].GetInt32(),
                Drops = drops,
                Uses = uses,
            });
        }
        // kiranico 的物品索引里有 24 组「同名同内容、id 大小写不同」的镜像条目（如 锐爪 rBG1l / rBg1l），
        // 抓下来是重复行，这里按「名称 + 获取条数 + 用途条数」去重，列表里只留一条。
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return list.Where(i => seen.Add($"{i.Name}|{i.Drops.Count}|{i.Uses.Count}")).ToList();
    }

    private static string KindName(string? k) => k switch
    {
        "g" => "gather",
        "m" => "monster",
        "q" => "quest",
        "t" => "tailrider",
        _ => k ?? "",
    };

    private static string UseName(string? k) => k switch
    {
        "w" => "weapon",
        "a" => "armor",
        "c" => "charm",
        _ => k ?? "",
    };
}
