using System.Reflection;
using System.Text.Json;

namespace MhwSave.Core;

// ---------- 数据模型（对应 Data/*.json，字段名大小写不敏感） ----------

public sealed class ArmorSkillDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Level { get; set; }
}

public sealed class MaterialDto
{
    public string Name { get; set; } = "";
    public int Qty { get; set; }
}

/// <summary>制作素材清单的可显示形式：材料名×数量，用顿号连接。</summary>
public static class MaterialFmt
{
    /// <summary>单元格里最多展开几项，其余折叠成「…等 N 种」，避免顶级武器几十种素材把行撑爆。</summary>
    public const int CellMax = 6;

    /// <summary>「每项一行」的单元格最多列几行，其余折叠成「…等 N 种」。</summary>
    public const int LineMax = 8;

    private static string ItemText(MaterialDto m) => m.Qty > 1 ? $"{m.Name}×{m.Qty}" : m.Name;

    public static string Join(IReadOnlyList<MaterialDto>? list)
    {
        if (list is null || list.Count == 0) return "—";
        return string.Join("、", list.Select(ItemText));
    }

    /// <summary>
    /// 每项一行（表格里逐行对齐，比顿号平铺好认）。材料种类多时只列前 max 行。
    /// 套装五件合计动辄十几项，调用方可以传更小的 max 把行高压住。
    /// </summary>
    public static string JoinLines(IReadOnlyList<MaterialDto>? list, int max = LineMax)
    {
        if (list is null || list.Count == 0) return "—";
        var items = list.Where(m => !string.IsNullOrWhiteSpace(m.Name)).ToList();
        if (items.Count == 0) return "—";

        var shown = items.Count <= max ? items : items.Take(max).ToList();
        string body = string.Join("\n", shown.Select(ItemText));
        return items.Count <= max ? body : $"{body}\n…等 {items.Count} 种";
    }

    /// <summary>同名合并后每项一行（套装五件的材料合计用）。</summary>
    public static string JoinGroupedLines(IEnumerable<MaterialDto> items, int max = LineMax) => JoinLines(Group(items), max);

    /// <summary>单元格用：超过 CellMax 项时折叠，并提示总种类数。</summary>
    public static string JoinCell(IReadOnlyList<MaterialDto>? list)
    {
        if (list is null || list.Count == 0) return "—";
        if (list.Count <= CellMax) return Join(list);
        var head = string.Join("、", list.Take(CellMax).Select(m => m.Qty > 1 ? $"{m.Name}×{m.Qty}" : m.Name));
        return $"{head} …等 {list.Count} 种";
    }

    /// <summary>把同名材料合并后再拼（套装五件的材料合计用）。</summary>
    public static string JoinGrouped(IEnumerable<MaterialDto> items)
    {
        var g = Group(items);
        return Join(g);
    }

    public static string JoinGroupedCell(IEnumerable<MaterialDto> items)
    {
        var g = Group(items);
        return JoinCell(g);
    }

    private static List<MaterialDto> Group(IEnumerable<MaterialDto> items) =>
        items.Where(m => !string.IsNullOrWhiteSpace(m.Name))
            .GroupBy(m => m.Name)
            .Select(x => new MaterialDto { Name = x.Key, Qty = x.Sum(y => y.Qty) })
            .OrderByDescending(m => m.Qty).ThenBy(m => m.Name, StringComparer.Ordinal)
            .ToList();
}

public sealed class ResistDto
{
    public int Fire { get; set; }
    public int Water { get; set; }
    public int Thunder { get; set; }
    public int Ice { get; set; }
    public int Dragon { get; set; }
}

public sealed class ArmorPieceDto
{
    public string Name { get; set; } = "";
    public string Part { get; set; } = "";
    public string PartCn { get; set; } = "";

    /// <summary>
    /// 旧译名/别名。同一件防具在不同译名源里可能叫两个名字（如台译「弧锁头盔」≈ 简中「蒸汽贵族头盔」），
    /// 显示统一用简中名，旧名放这里只为了让搜索两个词都能命中。
    /// </summary>
    public string Alias { get; set; } = "";

    public int Defense { get; set; }
    public int DefenseMax { get; set; }
    public int DefenseAug { get; set; }
    public ResistDto Res { get; set; } = new();
    public List<int> Slots { get; set; } = new();
    public List<ArmorSkillDto> Skills { get; set; } = new();
    public List<MaterialDto> Materials { get; set; } = new();

    /// <summary>稀有度（R1~R12），加载时从所属套装继承（armors.json 里只有套装有 rarity）。</summary>
    public int Rarity { get; set; }

    /// <summary>所属套装名，如「精英·风火轮」。</summary>
    public string SetName { get; set; } = "";

    /// <summary>所属套装 id（armors.json 的套装 id），套装技能按它反查。</summary>
    public int SetId { get; set; }

    /// <summary>所属套装提供的套装技能 slug（英文），无套装技能时为空。</summary>
    public string BonusSlug { get; set; } = "";

    /// <summary>所属套装提供的套装技能中文名，如「蛮颚龙之力」。</summary>
    public string BonusName { get; set; } = "";

    public string RarityText => Rarity <= 0 ? "—" : $"R{Rarity}";
    public string SlotText => Slots.Count == 0 ? "—" : string.Join("-", Slots.Select(s => s == 0 ? "?" : s.ToString()));
    public string SkillText => Skills.Count == 0 ? "—" : string.Join("  ", Skills.Select(s => $"{s.Name} Lv{s.Level}"));

    /// <summary>每项一行的技能清单（防具单件表用；配装卡片仍用上面的横向短版）。</summary>
    public string SkillTextLines => Skills.Count == 0
        ? "—"
        : string.Join("\n", Skills.Select(s => $"{s.Name} Lv{s.Level}"));

    // ---------- 单件视图（数据库「防具单件」表 + 搜索用）----------

    /// <summary>最大孔级，0 = 无槽。排序、筛选用数值，别去解析 SlotText。</summary>
    public int MaxSlot => Slots.Count == 0 ? 0 : Slots.Max();

    /// <summary>单件自带技能等级合计（排序用）。</summary>
    public int SkillLevelSum => Skills.Sum(s => s.Level);

    public string DefenseText => Defense.ToString("N0");

    public string PartBonusText => string.IsNullOrEmpty(BonusName) ? "—" : BonusName;

    public string MaterialText => MaterialFmt.JoinGroupedLines(Materials);

    public string MaterialFullText => MaterialFmt.JoinGrouped(Materials);

    /// <summary>游戏内的装备说明文（mhdatalab 的 description）。</summary>
    public string Desc { get; set; } = "";

    /// <summary>解锁条件，加载时从所属套装继承；空 = 没有额外条件。</summary>
    public List<string> UnlockConds { get; set; } = new();

    /// <summary>表格里「条件」列的摘要：只写第一条，多了加「等」，全文走提示。</summary>
    public string UnlockText => UnlockFmt.Summary(UnlockConds);

    public string UnlockTip => UnlockFmt.Tip(UnlockConds,
        "防具没有额外解锁条件：素材齐备即可在铁匠铺制作。");

    /// <summary>搜索命中范围：本名 + 旧译名 + 套装名 + 部位 + 技能 + 材料（一次拼好，避免每帧重建）。</summary>
    private string? _searchBlob;
    public string SearchBlob => _searchBlob ??= string.Join(" ",
        Name, Alias, SetName, PartCn, BonusName,
        string.Join(" ", Skills.Select(s => s.Name)),
        string.Join(" ", Materials.Select(m => m.Name)));
}

public sealed class ArmorSetDto
{
    /// <summary>
    /// 套装表里「技能合计 / 五件材料合计」各自最多列几行。五件合计动辄十几项，
    /// 两列都竖排会把行高撑到 180px 一屏只剩 3 套，所以套装比单件收得更紧。
    /// </summary>
    public const int CellLines = 5;

    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public int Rarity { get; set; }
    public List<ArmorPieceDto> Pieces { get; set; } = new();

    public string RarityText => $"R{ Rarity }";

    /// <summary>套装图标借用头部那件的图标（没有头就取第一件）。</summary>
    public string IconName => (Pieces.FirstOrDefault(p => p.Part == "head") ?? Pieces.FirstOrDefault())?.Name ?? "";

    /// <summary>五件自带技能的合计：每项一行（技能多时只列前 10 项）。</summary>
    public string SkillSummary
    {
        get
        {
            var lines = Pieces.SelectMany(p => p.Skills)
                .GroupBy(s => s.Name)
                .Select(g => $"{g.Key}+{g.Sum(x => x.Level)}")
                .ToList();
            if (lines.Count == 0) return "—";
            if (lines.Count <= CellLines) return string.Join("\n", lines);
            return string.Join("\n", lines.Take(CellLines)) + $"\n…等 {lines.Count} 项";
        }
    }
    public string PieceNames => Pieces.Count == 0
        ? "—"
        : string.Join(" / ", Pieces.Take(2).Select(p => p.Name)) + (Pieces.Count > 2 ? $" 等{Pieces.Count}件" : "");

    /// <summary>套装五件的部位（头/身/腕/腰/腿），比重复套装名的长件名更适合列表展示。</summary>
    public string PartSummary => Pieces.Count == 0
        ? "—"
        : string.Join(" ", Pieces.Select(p => string.IsNullOrEmpty(p.PartCn) ? p.Part : p.PartCn));

    public string DefenseText => Pieces.Count == 0 ? "—" : Pieces.Sum(p => p.Defense).ToString("N0");

    /// <summary>五件防御合计的数值形式（排序、筛选用，别去解析 DefenseText 的千分位）。</summary>
    public int DefenseSum => Pieces.Sum(p => p.Defense);

    /// <summary>五件自带技能等级合计（排序用）。</summary>
    public int SkillLevelSum => Pieces.Sum(p => p.Skills.Sum(s => s.Level));

    public int PieceCount => Pieces.Count;

    // ---------- 制作素材 / 解锁条件 ----------
    public string MaterialText => MaterialFmt.JoinGroupedLines(Pieces.SelectMany(p => p.Materials), CellLines);

    /// <summary>五件合计的完整材料清单，供悬停提示使用。</summary>
    public string MaterialFullText => MaterialFmt.JoinGrouped(Pieces.SelectMany(p => p.Materials));

    /// <summary>
    /// 解锁条件（mhdatalab 的 unlockConditions，外层 AND、内层 OR 已经摊平成一句话一条）。
    /// 空 = 游戏里没有额外开关，素材到手就能做。
    /// </summary>
    public List<string> UnlockConds { get; set; } = new();

    public string UnlockText => UnlockFmt.Summary(UnlockConds);

    public string UnlockTip => UnlockFmt.Tip(UnlockConds,
        "防具没有额外的解锁条件：五件都是素材制作，素材齐备就能在铁匠铺做。"
        + "\n（α/β 件共用素材表，这里按五件合计去重。）");

    /// <summary>
    /// 套装的搜索命中范围：套装名 + slug + 技能摘要 + 五件部件名 + 旧译名 + 材料名。
    /// 只搜套装名的话，「蒸汽贵族」套五件的旧译名是「弧锁头盔」，用户拿部件名来搜就会一无所获。
    /// </summary>
    private string? _searchBlob;
    public string SearchBlob => _searchBlob ??= string.Join(" ",
        Name, Slug, SkillSummary,
        string.Join(" ", Pieces.Select(p => p.Name)),
        string.Join(" ", Pieces.Select(p => p.Alias).Where(a => a.Length > 0)),
        string.Join(" ", Pieces.SelectMany(p => p.Materials).Select(m => m.Name).Distinct()));
}

/// <summary>
/// 解锁条件的显示格式：表格列里只放一条摘要（列窄），悬停看全部。
/// 「剧情标记 N」是存档里的任务/活动 flag，玩家看不懂编号，只放在提示里当追溯线索。
/// </summary>
internal static class UnlockFmt
{
    const string FlagPrefix = "剧情标记";

    public static string Summary(List<string>? conds)
    {
        if (conds is not { Count: > 0 }) return "素材齐备";
        var real = conds.Where(c => !c.StartsWith(FlagPrefix, StringComparison.Ordinal)).ToList();
        var use = real.Count > 0 ? real : conds;
        return use.Count > 1 ? use[0] + " 等" : use[0];
    }

    public static string Tip(List<string>? conds, string fallback)
    {
        if (conds is not { Count: > 0 }) return fallback;
        var real = conds.Where(c => !c.StartsWith(FlagPrefix, StringComparison.Ordinal)).ToList();
        var flags = conds.Where(c => c.StartsWith(FlagPrefix, StringComparison.Ordinal)).ToList();

        var lines = new List<string> { "解锁条件" };
        foreach (var c in real) lines.Add("· " + c);
        if (real.Count == 0) lines.Add("· 无额外条件");
        if (flags.Count > 0)
        {
            lines.Add("");
            lines.Add("追溯信息（存档 flag，游戏里不显示）");
            foreach (var f in flags) lines.Add("· " + f);
        }
        return string.Join("\n", lines);
    }
}

/// <summary>防具说明文与套装解锁条件（来源 mhdatalab，tools/ArmorMetaGen 生成）。</summary>
public sealed class ArmorMetaFileDto
{
    public string Source { get; set; } = "";

    /// <summary>键 = "套装id|件名"，值 = 说明文。</summary>
    public Dictionary<string, string> PieceDesc { get; set; } = new(StringComparer.Ordinal);

    /// <summary>键 = 套装 id 的字符串，值 = 条件列表（每条之间是 AND）。</summary>
    public Dictionary<string, List<string>> SetUnlock { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>技能上限解锁规则（极意）。</summary>
public sealed class SkillCapDto
{
    public string Name { get; set; } = "";

    /// <summary>没有极意时的基础上限。</summary>
    public int BaseMax { get; set; }

    /// <summary>极意后的上限（= skills.json 的 maxLevel，仅作展示与自检）。</summary>
    public int FinalMax { get; set; }

    /// <summary>能突破上限的套装技能清单，任一满足即可。</summary>
    public List<CapUnlockDto> Unlocks { get; set; } = new();

    /// <summary>一行说明，如「碎龙的真髓 Lv3（3 件） 或 碎龙之斗志 Lv2（4 件）」。</summary>
    public string UnlockText => Unlocks.Count == 0
        ? "—"
        : string.Join(" 或 ", Unlocks.Select(u => $"{u.Bonus} Lv{u.Level}（{u.Pieces} 件）"));
}

/// <summary>一条「穿某套装技能到某档 → 解锁上限」。</summary>
public sealed class CapUnlockDto
{
    public string Bonus { get; set; } = "";
    public int Level { get; set; }
    public int Pieces { get; set; }
}

public sealed class SkillCapFileDto
{
    public string Source { get; set; } = "";

    /// <summary>无条件解放全部技能上限的套装技能（黑龙的传说 Lv2）。</summary>
    public List<CapUnlockDto> UnlockAll { get; set; } = new();

    public List<SkillCapDto> Skills { get; set; } = new();
}

public sealed class WeaponDto
{
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Type { get; set; } = "";
    public string TypeCn { get; set; } = "";
    public int Rarity { get; set; }
    public int Attack { get; set; }
    public string? Element { get; set; }
    public int ElementValue { get; set; }
    public string? Note { get; set; }
    public int Affinity { get; set; }
    public int Defense { get; set; }
    public List<int> Slots { get; set; } = new();

    public string SlotText => Slots.Count == 0 ? "—" : string.Join("-", Slots);
    public string RarityText => Rarity <= 0 ? "—" : $"R{Rarity}";

    /// <summary>最高孔位等级（0 = 没有孔）；筛选「最高槽」和按槽排序用。</summary>
    public int MaxSlot => Slots.Count == 0 ? 0 : Slots.Max();

    // 属性英文键统一转中文，避免表格里出现 dragon / thunder 这类原文
    public static string ElementCn(string e) => e.ToLowerInvariant() switch
    {
        "fire" => "火",
        "water" => "水",
        "ice" => "冰",
        "thunder" => "雷",
        "dragon" => "龙",
        "poison" => "毒",
        "paralysis" => "麻痹",
        "sleep" => "睡眠",
        "blast" => "爆破",
        "stun" => "昏厥",
        "exhaust" => "减气",
        "none" => "无",
        _ => e
    };

    public string ElementText => Element is null
        ? "—"
        : (ElementValue == 0 ? ElementCn(Element) : $"{ElementCn(Element)} {ElementValue}");

    /// <summary>属性名（无属性返回「无」），供筛选器分组。</summary>
    public string ElementName => string.IsNullOrEmpty(Element) ? "无" : ElementCn(Element);

    // ---------- 制作素材 / 解锁条件 ----------
    /// <summary>true = 锻造台直接制作；false = 只能由前置武器升级。</summary>
    public bool Craftable { get; set; }
    /// <summary>前置武器（升级来源），空表示无。</summary>
    public string Predecessor { get; set; } = "";
    public List<MaterialDto> Materials { get; set; } = new();
    public List<MaterialDto> UpgradeMaterials { get; set; } = new();
    /// <summary>解锁条件，例如「黑龙」（需先讨伐/推进到该内容）。</summary>
    public string Unlock { get; set; } = "";
    /// <summary>制作/强化费用（z）。</summary>
    public int Cost { get; set; }

    /// <summary>材料列：直接制作的给制作材料，靠升级的给强化材料（每项一行，超长折叠）。</summary>
    public string MaterialText => Materials.Count > 0
        ? MaterialFmt.JoinLines(Materials)
        : MaterialFmt.JoinLines(UpgradeMaterials);

    /// <summary>完整材料清单，供悬停提示使用。</summary>
    public string MaterialFullText => Materials.Count > 0
        ? MaterialFmt.Join(Materials)
        : MaterialFmt.Join(UpgradeMaterials);

    /// <summary>条件列：能不能直接做、从哪把武器升上来、要不要先解锁。</summary>
    public string CraftText
    {
        get
        {
            string core;
            if (Predecessor.Length > 0) core = $"强化 · 前置「{Predecessor}」";
            else if (Craftable) core = "可直接制作";
            else core = "不可制作（鉴定/活动获得）";

            if (Unlock.Length > 0) core += $"\n解锁：{Unlock}";
            return core;
        }
    }

    public string CostText => Cost <= 0 ? "" : Cost >= 10000 ? $"{Cost / 10000.0:0.#}万z" : $"{Cost}z";
}

public sealed class CharmDto
{
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public int Rarity { get; set; }
    public List<ArmorSkillDto> Skills { get; set; } = new();
    public string SkillText => string.Join("  ", Skills.Select(s => $"{s.Name} Lv{s.Level}"));
    public string RarityText => Rarity <= 0 ? "—" : $"R{Rarity}";

    /// <summary>技能条数与等级合计（排序、筛「单/双技能」用）。</summary>
    public int SkillCount => Skills.Count;
    public int SkillLevelSum => Skills.Sum(s => s.Level);

    // ---------- 制作素材 / 解锁条件 ----------
    public bool Craftable { get; set; }
    /// <summary>前置护石（上一级），空表示无。</summary>
    public string Predecessor { get; set; } = "";
    public List<MaterialDto> Materials { get; set; } = new();
    /// <summary>必须先解锁（讨伐/探索开放）才能获取的素材名。</summary>
    public List<string> UnlockMaterials { get; set; } = new();

    public string MaterialText => MaterialFmt.JoinLines(Materials);

    /// <summary>完整材料清单，供悬停提示使用。</summary>
    public string MaterialFullText => MaterialFmt.Join(Materials);

    public string CraftText
    {
        get
        {
            string core = Predecessor.Length > 0
                ? $"强化 · 前置「{Predecessor}」"
                : (Craftable ? "可直接制作" : "不可制作");
            return UnlockMaterials.Count > 0
                ? $"{core}\n素材需解锁：{string.Join("、", UnlockMaterials)}"
                : core;
        }
    }

    /// <summary>解锁条件明细（放在悬停提示里，避免表格被撑长）。</summary>
    public string UnlockText => UnlockMaterials.Count == 0
        ? ""
        : "需要先解锁的素材：" + string.Join("、", UnlockMaterials);
}

public sealed class SkillRankLevelDto
{
    public int Level { get; set; }
    /// <summary>套装词条这一档需要穿几件；常规词条为 0。</summary>
    public int Pieces { get; set; }
    public string Text { get; set; } = "";

    /// <summary>等级徽章文本。</summary>
    public string LevelText => $"Lv{Level}";
}

/// <summary>skillranks.json 的一条：按 slug/name 与 skills.json 对齐，补上「每一级效果」。</summary>
public sealed class SkillRankTableDto
{
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public List<SkillRankLevelDto> Ranks { get; set; } = new();
}

public sealed class SkillRankFileDto
{
    public string Source { get; set; } = "";
    public int Count { get; set; }
    public List<SkillRankTableDto> Items { get; set; } = new();
}

public sealed class SkillDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Desc { get; set; } = "";
    public int MaxLevel { get; set; }
    public string Series { get; set; } = "";

    /// <summary>每一级效果（来自 poedb 的「技能说明」列）。加载时按 slug → name 回填。</summary>
    public List<SkillRankLevelDto> Ranks { get; set; } = new();

    /// <summary>系列技能（套装词条）：Lv 数字代表触发所需装备件数，不是可叠加的等级。</summary>
    public bool IsSeries => Series == "1";

    public string LevelText => MaxLevel > 0 ? $"Lv{MaxLevel}" : "—";

    /// <summary>
    /// 效果列文本。套装词条的 Desc 是 poedb 把各级效果用「/」拼起来的一段（和右侧分级列重复），
    /// 这里换成一句解释，避免同一份内容在同一行里出现两遍。
    /// </summary>
    public string EffectText => IsSeries
        ? "系列技能：同一套装穿够指定件数后自动生效，具体效果见右侧各级。"
        : Desc;
}

public sealed class HabitatDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class MonsterRankDto
{
    public string Label { get; set; } = "";
    public int Hp { get; set; }
}

public sealed class MonsterDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Size { get; set; } = "";
    public string Species { get; set; } = "";
    public string Danger { get; set; } = "";
    public string CaptureRate { get; set; } = "";
    public string BaseHp { get; set; } = "";
    public Dictionary<string, int> Res { get; set; } = new();
    public List<MonsterRankDto> Ranks { get; set; } = new();
    public List<HabitatDto> Habitats { get; set; } = new();
    public List<string> Parts { get; set; } = new();
    public string Notes { get; set; } = "";
    public string Tips { get; set; } = "";

    public string SizeText => Size switch { "large" => "大型", "small" => "小型", "guiding" => "聚魔之地", _ => Size };
    public string DangerText => string.IsNullOrEmpty(Danger) ? "—" : Danger;

    /// <summary>危险度的数值形式（空 = 0，排在最后；排序、筛选用）。</summary>
    public int DangerValue => int.TryParse(Danger, out int v) ? v : 0;

    /// <summary>各等级血量里的最高值（排序用；没有分级血量就取 BaseHp 的首个数字）。</summary>
    public int MaxHp
    {
        get
        {
            if (Ranks.Count > 0) return Ranks.Max(r => r.Hp);
            return int.TryParse(BaseHp, out int v) ? v : 0;
        }
    }

    public int PartCount => Parts.Count;
    public string HpText => Ranks.Count == 0 ? (BaseHp.Length > 0 ? BaseHp : "—")
        : string.Join(" / ", Ranks.Select(r => $"{r.Label}:{r.Hp:N0}"));
    public string HabitatText => Habitats.Count == 0
        ? "—"
        : string.Join("、", Habitats.Take(2).Select(h => h.Name)) + (Habitats.Count > 2 ? $" 等{Habitats.Count}处" : "");
    public string PartText => Parts.Count == 0
        ? "—"
        : string.Join("、", Parts.Take(2)) + (Parts.Count > 2 ? $" 等{Parts.Count}个" : "");
    public string WeakText
    {
        get
        {
            if (Res.Count == 0) return "—";
            var names = new Dictionary<string, string> { ["fire"] = "火", ["water"] = "水", ["thunder"] = "雷", ["ice"] = "冰", ["dragon"] = "龙" };
            var list = names.Where(kv => Res.TryGetValue(kv.Key, out var v) && v >= 2)
                            .OrderByDescending(kv => Res[kv.Key])
                            .Select(kv => $"{kv.Value}{Res[kv.Key]}★");
            return string.Join(" ", list) is { Length: > 0 } s ? s : "无";
        }
    }
}

public sealed class LocationDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public int Areas { get; set; }
    public List<string> Camps { get; set; } = new();

    public string CampText => Camps.Count == 0 ? "—" : string.Join(" / ", Camps);
}

public sealed class LayeredPieceDto
{
    public string Name { get; set; } = "";
    public string PartCn { get; set; } = "";
    public List<MaterialDto> Materials { get; set; } = new();
    public string MaterialText => MaterialFmt.JoinLines(Materials);
}

public sealed class LayeredSetDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public int Rarity { get; set; }
    public List<LayeredPieceDto> Pieces { get; set; } = new();
    public string PieceText => string.Join(" / ", Pieces.Select(p => p.Name));

    public int PieceCount => Pieces.Count;
}

/// <summary>套装技能的一档：穿满 <see cref="Pieces"/> 件即得到 <see cref="Level"/> 级。</summary>
public sealed class SetBonusRankDto
{
    public int Pieces { get; set; }
    public int Level { get; set; }
    public string Effect { get; set; } = "";
}

/// <summary>套装技能（系列技能），如「蛮颚龙之力」。</summary>
public sealed class SetBonusDto
{
    public string Slug { get; set; } = "";
    public string Name { get; set; } = "";
    public int MaxLevel { get; set; }
    public string Desc { get; set; } = "";
    public List<SetBonusRankDto> Ranks { get; set; } = new();

    /// <summary>例如「3件 / 4件」。</summary>
    public string RankText => Ranks.Count == 0 ? "—"
        : string.Join(" / ", Ranks.OrderBy(r => r.Level).ThenBy(r => r.Pieces).Select(r => $"{r.Pieces}件"));

    /// <summary>
    /// 面向界面的说明：写明每档「几件 → Lv几」，不再直接使用原始 desc 里的 LvN
    /// （原始 desc 的 LvN 大多是件数，星辰的祝福是档位等级，而且段落顺序也不一定和档位一致）。
    /// </summary>
    public string DisplayDesc
    {
        get
        {
            if (Ranks.Count == 0) return Desc;
            return string.Join(" / ", Ranks
                .OrderBy(r => r.Level).ThenBy(r => r.Pieces)
                .Select(r => $"{r.Pieces}件 Lv{r.Level}：{EffectTextOf(r)}"));
        }
    }

    /// <summary>套装技能详情/防具详情里一行摘要：「2件 挑战者·极意 Lv1 / 4件 炮术·极意 Lv2」。</summary>
    public string RankSummary => Ranks.Count == 0 ? ""
        : string.Join(" / ", Ranks.OrderBy(r => r.Level).ThenBy(r => r.Pieces)
            .Select(r => $"{r.Pieces}件 {EffectNameOf(r)} Lv{r.Level}"));

    /// <summary>取某一档的中文效果文本：先按件数匹配原始 desc 段，再按等级兜底（如星辰的祝福）。</summary>
    public string EffectTextOf(SetBonusRankDto rank)
    {
        var segs = new Dictionary<int, string>();
        foreach (var raw in SplitDesc(Desc))
        {
            var m = System.Text.RegularExpressions.Regex.Match(raw, @"^Lv(\d+)\s+(.*)$");
            if (!m.Success) continue;
            int n = int.Parse(m.Groups[1].Value);
            string text = m.Groups[2].Value.Trim();
            if (text.Length > 0 && !segs.ContainsKey(n)) segs[n] = text;
        }
        if (segs.TryGetValue(rank.Pieces, out var byPiece)) return byPiece;
        if (segs.TryGetValue(rank.Level, out var byLevel)) return byLevel;
        return rank.Effect;
    }

    /// <summary>某一档效果的名字（如「炮术·极意」）。</summary>
    public string EffectNameOf(SetBonusRankDto rank)
    {
        string text = EffectTextOf(rank).Trim();
        int sp = text.IndexOfAny(new[] { ' ', '　' });
        return sp > 0 ? text[..sp] : text;
    }

    /// <summary>某一档效果名后面的中文说明（不含效果名本身）。</summary>
    public string EffectDescOf(SetBonusRankDto rank)
    {
        string text = EffectTextOf(rank).Trim();
        int sp = text.IndexOfAny(new[] { ' ', '　' });
        return sp > 0 ? text[(sp + 1)..].Trim() : "";
    }

    /// <summary>desc 各档之间用「 / 」（两侧有空格的斜杠）分隔；效果正文里的「属性解放/装填扩充」不能拆开。</summary>
    private static IEnumerable<string> SplitDesc(string? desc)
        => System.Text.RegularExpressions.Regex
            .Split((desc ?? "").Trim(), @"\s+/\s*")
            .Select(x => x.Trim())
            .Where(x => x.Length > 0);

    /// <summary>穿 <paramref name="pieces"/> 件时得到的等级，未达最低档返回 0。</summary>
    public int LevelFor(int pieces)
    {
        var lv = 0;
        foreach (var r in Ranks)
        {
            if (pieces >= r.Pieces && r.Level > lv) lv = r.Level;
        }
        return lv;
    }
}

/// <summary>setbonus.json 的整体结构（套装 id → 套装技能 slug 的桥接表 + 技能本体）。</summary>
public sealed class SetBonusFileDto
{
    public string Source { get; set; } = "";
    public List<SetBonusDto> Bonuses { get; set; } = new();
    public List<SetBonusLinkDto> Sets { get; set; } = new();
}

public sealed class SetBonusLinkDto
{
    public int SetId { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public int Rarity { get; set; }
    public string Bonus { get; set; } = "";
}

// ---------- 数据仓库 ----------

public sealed class MhwDatabase
{
    static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true };
    static MhwDatabase? _current;
    public static MhwDatabase Current => _current ??= Load();

    public IReadOnlyList<ArmorSetDto> ArmorSets { get; private init; } = Array.Empty<ArmorSetDto>();
    public IReadOnlyList<WeaponDto> Weapons { get; private init; } = Array.Empty<WeaponDto>();
    public IReadOnlyList<CharmDto> Charms { get; private init; } = Array.Empty<CharmDto>();
    public IReadOnlyList<SkillDto> Skills { get; private init; } = Array.Empty<SkillDto>();
    public IReadOnlyList<MonsterDto> Monsters { get; private init; } = Array.Empty<MonsterDto>();
    public IReadOnlyList<LocationDto> Locations { get; private init; } = Array.Empty<LocationDto>();
    public IReadOnlyList<LayeredSetDto> Layered { get; private init; } = Array.Empty<LayeredSetDto>();
    public IReadOnlyList<DecorationCatalog.DecoInfo> Decorations { get; private init; } = Array.Empty<DecorationCatalog.DecoInfo>();
    public IReadOnlyList<ArmorPieceDto> AllArmorPieces { get; private init; } = Array.Empty<ArmorPieceDto>();

    /// <summary>素材（道具）详情，来自 kiranico：说明文 + 获取途径 + 用于制作。</summary>
    public IReadOnlyList<ItemDto> Items { get; private init; } = Array.Empty<ItemDto>();

    /// <summary>素材名（去空格归一）→ 素材，供材料单元格点击跳转。</summary>
    public IReadOnlyDictionary<string, ItemDto> ItemByName { get; private init; }
        = new Dictionary<string, ItemDto>(StringComparer.Ordinal);

    /// <summary>
    /// 按名字找素材。装备材料表里的名字来自 poedb，和 kiranico 的写法偶有空格/后缀差异，
    /// 所以先精确、再去空格、最后退到「包含」。
    /// </summary>
    public ItemDto? FindItem(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (ItemByName.TryGetValue(NormalizeItemKey(name), out var hit)) return hit;

        var key = NormalizeItemKey(name);
        foreach (var kv in ItemByName)
        {
            if (kv.Key.Contains(key, StringComparison.Ordinal) || key.Contains(kv.Key, StringComparison.Ordinal))
                return kv.Value;
        }
        return null;
    }

    internal static string NormalizeItemKey(string name) =>
        new string(name.Where(c => !char.IsWhiteSpace(c)).ToArray()).Trim();


    /// <summary>全部套装技能（69 个），键为英文 slug。</summary>
    public IReadOnlyDictionary<string, SetBonusDto> SetBonuses { get; private init; }
        = new Dictionary<string, SetBonusDto>();

    /// <summary>套装 id → 它提供的套装技能 slug。</summary>
    public IReadOnlyDictionary<int, string> SetBonusBySetId { get; private init; }
        = new Dictionary<int, string>();

    /// <summary>技能名 → 上限解锁规则（极意）。没进这张表的技能，上限就是 skills.json 的 maxLevel。</summary>
    public IReadOnlyDictionary<string, SkillCapDto> SkillCaps { get; private init; }
        = new Dictionary<string, SkillCapDto>(StringComparer.Ordinal);

    /// <summary>无条件解放全部技能上限的套装技能（黑龙的传说 Lv2）。</summary>
    public IReadOnlyList<CapUnlockDto> SkillCapUnlockAll { get; private init; } = Array.Empty<CapUnlockDto>();

    /// <summary>
    /// 套装技能中文名 → 技能本体。poedb 把下位「Legiana Blessing」和上位「Legiana Favor」
    /// 都译成了「风漂龙之恩宠」，重名只能留一个：留档位更全的那个（上位 2/4 件那套），
    /// 否则按名字加目标时会撞 key 直接崩。
    /// </summary>
    public IReadOnlyDictionary<string, SetBonusDto> SetBonusByName { get; private init; }
        = new Dictionary<string, SetBonusDto>();

    public string LoadError { get; private init; } = "";

    static MhwDatabase Load()
    {
        try
        {
            var sets = LoadJson<List<ArmorSetDto>>("armors.json") ?? new();
            var bonusFile = LoadJson<SetBonusFileDto>("setbonus.json") ?? new();

            var bonusBySlug = bonusFile.Bonuses
                .Where(b => !string.IsNullOrEmpty(b.Slug))
                .GroupBy(b => b.Slug)
                .ToDictionary(g => g.Key, g => g.First());

            var bonusBySetId = new Dictionary<int, string>();
            foreach (var link in bonusFile.Sets)
            {
                if (!string.IsNullOrEmpty(link.Bonus) && bonusBySetId.ContainsKey(link.SetId) == false)
                {
                    bonusBySetId[link.SetId] = link.Bonus;
                }
            }

            var pieces = sets.SelectMany(s => s.Pieces.Select(p =>
            {                // 稀有度只存在于套装层，加载时下发给每一件，配装按稀有度过滤要用
                p.Rarity = s.Rarity;
                p.SetName = s.Name;
                p.SetId = s.Id;
                if (bonusBySetId.TryGetValue(s.Id, out var bs))
                {
                    p.BonusSlug = bs;
                    if (bonusBySlug.TryGetValue(bs, out var bdto)) p.BonusName = bdto.Name;
                }
                return p;
            })).ToList();

            // 名字 → 技能本体：重名的留档位更全的那个（见 SetBonusByName 注释）
            var bonusByName = bonusBySlug.Values
                .Where(b => !string.IsNullOrEmpty(b.Name))
                .GroupBy(b => b.Name, StringComparer.Ordinal)
                .ToDictionary(g => g.Key,
                              g => g.OrderByDescending(b => b.Ranks.Count)
                                    .ThenBy(b => b.Ranks.Count == 0 ? 99 : b.Ranks.Min(r => r.Pieces))
                                    .First(),
                              StringComparer.Ordinal);

            // 词条的「每一级效果」来自 poedb，独立一份文件；能对上就填，对不上就留空
            var skills = LoadJson<List<SkillDto>>("skills.json") ?? new();
            var rankFile = LoadJson<SkillRankFileDto>("skillranks.json");
            if (rankFile is { Items.Count: > 0 })
            {
                var bySlug = new Dictionary<string, List<SkillRankLevelDto>>(StringComparer.OrdinalIgnoreCase);
                var byName = new Dictionary<string, List<SkillRankLevelDto>>(StringComparer.Ordinal);
                foreach (var t in rankFile.Items)
                {
                    if (t.Ranks.Count == 0) continue;
                    // 「风漂龙之恩宠」在 skills.json 里有两条，只能靠 slug 区分，所以 slug 优先
                    if (!string.IsNullOrEmpty(t.Slug)) bySlug.TryAdd(t.Slug, t.Ranks);
                    if (!string.IsNullOrEmpty(t.Name)) byName.TryAdd(t.Name, t.Ranks);
                }

                foreach (var s in skills)
                {
                    if (!string.IsNullOrEmpty(s.Slug) && bySlug.TryGetValue(s.Slug, out var r1))
                    {
                        s.Ranks = r1;
                    }
                    else if (byName.TryGetValue(s.Name, out var r2))
                    {
                        s.Ranks = r2;
                    }
                }
            }

            // 套装词条统一校准为「档位等级 + 件数 + 中文效果」：
            // skills.json / skillranks.json 里系列词条的 LvN 其实是件数，直接显示会把
            // 碎龙之斗志的「2 件 Lv1」误显示成「Lv2」、「4 件 Lv2」误显示成「Lv4」。
            foreach (var s in skills)
            {
                if (!s.IsSeries) continue;
                SetBonusDto? bonus = null;
                if (!string.IsNullOrEmpty(s.Slug) && bonusBySlug.TryGetValue(s.Slug, out var bs)) bonus = bs;
                else if (!bonusByName.TryGetValue(s.Name, out bonus)) bonus = null;

                if (bonus == null || bonus.Ranks.Count == 0)
                {
                    // 条词库里有、但套装表和任何套装都没挂上的系列词条（蓄电池、新世界）：
                    // 仍按它自己的 skillranks 归一化，原始 Level 是件数，档位按件数升序重编为 Lv1..N。
                    if (s.Ranks.Count == 0) continue;
                    var raw = s.Ranks.OrderBy(r => r.Level).ToList();
                    var rebuilt = new List<SkillRankLevelDto>(raw.Count);
                    for (int i = 0; i < raw.Count; i++)
                        rebuilt.Add(new SkillRankLevelDto
                        {
                            Level = i + 1,
                            Pieces = Math.Max(1, raw[i].Level),
                            Text = raw[i].Text,
                        });
                    s.MaxLevel = rebuilt.Count;
                    s.Ranks = rebuilt;
                    s.Desc = string.Join(" / ", rebuilt.Select(r => $"{r.Pieces}件 Lv{r.Level}：{r.Text}"));
                    continue;
                }

                s.MaxLevel = bonus.Ranks.Max(r => r.Level);
                s.Desc = bonus.DisplayDesc;
                s.Ranks = bonus.Ranks
                    .OrderBy(r => r.Level).ThenBy(r => r.Pieces)
                    .Select(r => new SkillRankLevelDto
                    {
                        Level = r.Level,
                        Pieces = r.Pieces,
                        Text = bonus.EffectTextOf(r),
                    })
                    .ToList();
            }

            // 素材详情（kiranico 抓取）：紧凑数组格式，用 ItemCatalog 手工解析
            var items = LoadItems();

            // 说明文与解锁条件（mhdatalab）：套装条件下发给每一件，件的说明按 "套装id|件名" 取
            var meta = LoadJson<ArmorMetaFileDto>("armor_meta.json") ?? new ArmorMetaFileDto();
            foreach (var s in sets)
            {
                if (meta.SetUnlock.TryGetValue(s.Id.ToString(), out var conds) && conds is { Count: > 0 })
                    s.UnlockConds = conds;

                foreach (var p in s.Pieces)
                {
                    if (meta.PieceDesc.TryGetValue($"{s.Id}|{p.Name}", out var d) && !string.IsNullOrEmpty(d))
                        p.Desc = d;
                    if (s.UnlockConds.Count > 0) p.UnlockConds = s.UnlockConds;
                }
            }

            var capFile = LoadJson<SkillCapFileDto>("skillcaps.json") ?? new SkillCapFileDto();
            var capsByName = capFile.Skills
                .Where(c => !string.IsNullOrEmpty(c.Name))
                .GroupBy(c => c.Name, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

            return new MhwDatabase
            {
                ArmorSets = sets,
                Weapons = LoadJson<List<WeaponDto>>("weapons.json") ?? new(),
                Charms = LoadJson<List<CharmDto>>("charms.json") ?? new(),
                Skills = skills,
                Monsters = LoadJson<List<MonsterDto>>("monsters.json") ?? new(),
                Locations = LoadJson<List<LocationDto>>("locations.json") ?? new(),
                Layered = LoadJson<List<LayeredSetDto>>("layered.json") ?? new(),
                Decorations = DecorationCatalog.All,
                SetBonuses = bonusBySlug,
                SetBonusByName = bonusByName,
                SetBonusBySetId = bonusBySetId,
                SkillCaps = capsByName,
                SkillCapUnlockAll = capFile.UnlockAll,
                AllArmorPieces = pieces,
                Items = items,
                ItemByName = items
                    .Where(i => !string.IsNullOrWhiteSpace(i.Name))
                    .GroupBy(i => NormalizeItemKey(i.Name), StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal),
            };
        }
        catch (Exception ex)
        {
            return new MhwDatabase { LoadError = ex.Message };
        }
    }

    static T? LoadJson<T>(string file)
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = $"MhwSave.Core.Data.{file}";
        using var s = asm.GetManifestResourceStream(name);
        if (s is null) return default;
        return JsonSerializer.Deserialize<T>(s, Opt);
    }

    static List<ItemDto> LoadItems()
    {
        var asm = Assembly.GetExecutingAssembly();
        using var s = asm.GetManifestResourceStream("MhwSave.Core.Data.materials.json");
        if (s is null) return new List<ItemDto>();
        try
        {
            return ItemCatalog.Read(s);
        }
        catch
        {
            return new List<ItemDto>();
        }
    }
}
