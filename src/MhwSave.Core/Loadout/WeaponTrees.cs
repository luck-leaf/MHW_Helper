using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MhwSave.Core.Loadout;

/// <summary>
/// 武器树里的一个节点：某一把武器 + 它在树上的位置。
/// 游戏里加工屋的武器树是一棵带分叉的树（主干一路强化下去，中途分叉出别的支线），
/// 所以下拉里也要能看出「这把是第几层、是不是另起一支」。
/// </summary>
public sealed class WeaponStage
{
    public WeaponDto Weapon { get; init; } = null!;

    /// <summary>层数，根为 0。</summary>
    public int Depth { get; init; }

    /// <summary>true = 从上一层分叉出来的支线首把（父节点有多个后续分支，且自己不是第一个）。</summary>
    public bool IsBranchStart { get; init; }

    /// <summary>缩进层数（已按上限压平），界面用它换算左边距。</summary>
    public int Indent { get; init; }

    /// <summary>武器名（不含缩进）。</summary>
    public string Name { get; init; } = "";

    /// <summary>名字后面的信息，如「R5 · 攻 130 · 槽 1」。</summary>
    public string Info { get; init; } = "";

    /// <summary>纯文本（命令行排查用）：全角空格缩进 + 支线标记 + 名字 + 信息。</summary>
    public string Label { get; init; } = "";

    public override string ToString() => Label;
}

/// <summary>
/// 一条武器衍生：同一类型下按「素材来源」归成一组的武器。
/// 游戏加工屋的武器树是按素材家族分的（斩龙衍生、火龙衍生、矿石素材衍生、骨素材衍生……），
/// 分组直接采用 kiranico 武器页上标注的「XX衍生」（Data/weapon_families.json），
/// 没标注的（特别调查武器、初始武器）才退回按武器素材推断。
/// 组内再按 predecessor 还原强化链（同一组里可能有几条并行的链 / 几个独立的根）。
/// </summary>
public sealed class WeaponTree
{
    public string TypeCn { get; init; } = "";

    /// <summary>组内第一个根武器名（原样，带编号），如「斩龙弓I」。</summary>
    public string RootName { get; init; } = "";

    /// <summary>组内全部根武器名（前置在别的家族的武器也算根）。</summary>
    public IReadOnlyList<string> RootNames { get; init; } = Array.Empty<string>();

    /// <summary>衍生名，如「斩龙衍生」「矿石素材衍生」。</summary>
    public string Name { get; init; } = "";

    /// <summary>组内全部武器，先序（一条链走到底再换下一条）。</summary>
    public IReadOnlyList<WeaponStage> Stages { get; init; } = Array.Empty<WeaponStage>();

    public IEnumerable<WeaponDto> Weapons => Stages.Select(s => s.Weapon);

    public int Count => Stages.Count;

    public int MaxRarity => Stages.Count == 0 ? 0 : Stages.Max(s => s.Weapon.Rarity);

    /// <summary>这组里最强的一把（用来在下拉里给个印象）。</summary>
    public WeaponDto? Top =>
        Stages.Count == 0
            ? null
            : Stages.Select(s => s.Weapon)
                    .OrderByDescending(w => w.Rarity)
                    .ThenByDescending(w => w.Attack)
                    .First();

    /// <summary>
    /// 下拉里显示的文字。只有一把的走「单件」，其余带上数量和最强的一把。
    /// </summary>
    public string Display
    {
        get
        {
            if (Count <= 1) return $"{Name} · R{MaxRarity}";
            var top = Top;
            string tip = top != null && top.Name != Name ? $"，最强 {top.Name}" : "";
            return $"{Name} · {Count} 把{tip}";
        }
    }
}

/// <summary>武器衍生表的查询索引。</summary>
public sealed class WeaponTreeIndex
{
    private readonly Dictionary<string, WeaponTree> _byWeapon;

    internal WeaponTreeIndex(IReadOnlyList<WeaponTree> trees, Dictionary<string, WeaponTree> byWeapon)
    {
        Trees = trees;
        _byWeapon = byWeapon;
        Types = trees.Select(t => t.TypeCn).Distinct().ToList();
    }

    /// <summary>全部衍生，按武器类型顺序、同类型高阶在前。</summary>
    public IReadOnlyList<WeaponTree> Trees { get; }

    /// <summary>实际出现过的武器类型，已按游戏内顺序排好。</summary>
    public IReadOnlyList<string> Types { get; }

    /// <summary>某个类型的全部衍生；typeCn 为空表示不限类型。</summary>
    public IEnumerable<WeaponTree> OfType(string? typeCn) =>
        string.IsNullOrEmpty(typeCn) ? Trees : Trees.Where(t => t.TypeCn == typeCn);

    /// <summary>某把武器所属的衍生；数据库里没有这把武器时返回 null。</summary>
    public WeaponTree? TreeOf(string weaponName) =>
        _byWeapon.TryGetValue(weaponName, out var t) ? t : null;
}

/// <summary>把武器按「素材来源」归成「类型 → 衍生 → 具体武器」三级结构。</summary>
public static class WeaponTrees
{
    /// <summary>游戏内武器类型排列顺序。</summary>
    public static readonly IReadOnlyList<string> TypeOrder = new[]
    {
        "大剑", "太刀", "片手剑", "双剑", "大锤", "狩猎笛", "长枪", "铳枪",
        "斩斧", "盾斧", "操虫棍", "轻弩炮", "重弩炮", "弓",
    };

    /// <summary>前置链最长也就十来级，这里只防脏数据成环。</summary>
    private const int MaxDepth = 32;

    /// <summary>下拉里最多缩进几层，超过就压平 —— 否则深层武器名会被挤到看不见。</summary>
    private const int MaxIndent = 5;

    private const string Pad = "　";

    // ───────── 素材家族词表：家族名 → 会出现在 武器名 / 素材名 里的叫法 ─────────
    // 只有「亚种武器是从原种武器接着强化上去」的才归并到原种：苍/银火龙→火龙、樱/金火龙→雌火龙、
    // 痹毒龙→飞雷龙、黑轰龙→轰龙、雷颚龙→蛮颚龙、浮眠龙→浮空龙、黑角龙→角龙、凶爪龙→惨爪龙……
    // 硫斩龙、水妖鸟这类自己另起炉灶（从别的树分叉出来）的必须独立成家族，不能并进原种，
    // 否则会出现「斩龙衍生里混进罪罚弓（硫斩龙）」这种错位。
    private static readonly (string Family, string[] Keys)[] FamilyDefs =
    {
        ("雌火龙", new[] { "雌火龙", "樱火龙", "金火龙" }),
        ("火龙", new[] { "火龙", "苍火龙", "银火龙" }),
        ("角龙", new[] { "角龙", "黑角龙" }),
        ("麒麟", new[] { "麒麟" }),
        ("钢龙", new[] { "钢龙" }),
        ("炎妃龙", new[] { "炎妃龙" }),
        ("炎王龙", new[] { "炎王龙" }),
        ("熔岩龙", new[] { "熔岩龙" }),
        ("恐暴龙", new[] { "恐暴龙", "惶怒恐暴龙" }),
        ("贝希摩斯", new[] { "贝希摩斯" }),
        ("爆锤龙", new[] { "爆锤龙" }),
        ("大贼龙", new[] { "大贼龙" }),
        ("毒妖鸟", new[] { "毒妖鸟" }),
        ("水妖鸟", new[] { "水妖鸟" }),
        ("灭尽龙", new[] { "灭尽龙", "歼世灭尽龙" }),
        ("冥灯龙", new[] { "冥灯龙" }),
        ("熔山龙", new[] { "熔山龙" }),
        ("搔鸟", new[] { "搔鸟" }),
        ("泥鱼龙", new[] { "泥鱼龙" }),
        ("飞雷龙", new[] { "飞雷龙", "痹毒龙", "飞雷" }),
        ("浮空龙", new[] { "浮空龙", "浮眠龙" }),
        ("风漂龙", new[] { "风漂龙", "霜翼风漂龙" }),
        ("大痹贼龙", new[] { "大痹贼龙" }),
        ("惨爪龙", new[] { "惨爪龙", "凶爪龙" }),
        ("骨锤龙", new[] { "骨锤龙" }),
        ("尸套龙", new[] { "尸套龙", "雾瘴尸套龙", "死尸" }),
        ("岩贼龙", new[] { "岩贼龙" }),
        ("绚辉龙", new[] { "绚辉龙" }),
        ("鹿首精", new[] { "鹿首精", "古代鹿首精" }),
        ("黑龙", new[] { "黑龙" }),
        ("黑狼鸟", new[] { "黑狼鸟", "战痕黑狼鸟" }),
        ("金狮子", new[] { "金狮子", "激昂金狮子", "罗刹", "罗剎" }),
        ("轰龙", new[] { "轰龙", "黑轰龙" }),
        ("迅龙", new[] { "迅龙" }),
        ("冰牙龙", new[] { "冰牙龙", "霜刃冰牙龙" }),
        ("煌黑龙", new[] { "煌黑龙" }),
        ("雷狼龙", new[] { "雷狼龙" }),
        ("狱狼龙", new[] { "狱狼龙" }),
        ("碎龙", new[] { "碎龙", "猛爆碎龙" }),
        ("斩龙", new[] { "斩龙" }),
        ("硫斩龙", new[] { "硫斩龙" }),
        ("蛮颚龙", new[] { "蛮颚龙", "雷颚龙" }),
        ("冰鱼龙", new[] { "冰鱼龙" }),
        ("猛牛龙", new[] { "猛牛龙" }),
        ("冰呪龙", new[] { "冰呪龙", "冰龙" }),
        ("溟波龙", new[] { "溟波龙" }),
        ("天地煌啼龙", new[] { "天地煌啼龙" }),
        ("冥赤龙", new[] { "冥赤龙" }),
        ("爆鳞龙", new[] { "爆鳞龙", "红莲爆鳞龙" }),
        ("土砂龙", new[] { "土砂龙" }),
        ("眩鸟", new[] { "眩鸟" }),
    };

    private static readonly Dictionary<string, string> KeywordFamily = BuildKeywordMap();

    /// <summary>
    /// kiranico 武器页上标注的「XX衍生」分组（武器名 → 衍生名），内嵌在 Data/weapon_families.json。
    /// 这是权威分组：硫斩龙的弓（罪罚弓）在 kiranico 归「硫斩龙衍生」，不会混进「斩龙衍生」；
    /// 金色/铠罗/皇金/赤龙等特别调查武器与初始武器没有衍生区块，走下面的素材分类兜底。
    /// </summary>
    private static readonly Lazy<Dictionary<string, string>> OfficialFamilies = new(LoadOfficialFamilies);

    private static Dictionary<string, string> LoadOfficialFamilies()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var stream = typeof(WeaponTrees).Assembly
                .GetManifestResourceStream("MhwSave.Core.Data.weapon_families.json");
            if (stream == null) return map;
            using var doc = System.Text.Json.JsonDocument.Parse(stream);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) return map;
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Value.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    var fam = p.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(fam)) map[p.Name] = fam!;
                }
            }
        }
        catch
        {
            // 资源缺失或损坏时退回素材分类，不影响配装
        }
        return map;
    }

    /// <summary>长词优先：「硫斩龙」必须比「斩龙」先命中，「苍火龙」比「火龙」先命中。</summary>
    private static readonly string[] KeywordsByLength =
        KeywordFamily.Keys.OrderByDescending(k => k.Length).ToArray();

    private static Dictionary<string, string> BuildKeywordMap()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (family, keys) in FamilyDefs)
            foreach (var k in keys)
                map[k] = family;
        return map;
    }

    /// <summary>名字尾部的罗马数字。前置中文/全角符号，避免把英文名里的 I 当编号切掉。</summary>
    private static readonly Regex RomanTail = new(
        @"(?<=[\u4e00-\u9fa5\u3000-\u303f）】])\s*(?:I{1,3}|IV|V|VI{1,3}|IX|X)$",
        RegexOptions.Compiled);

    /// <summary>根武器名去掉尾部编号，得到基础名。</summary>
    public static string BaseName(string rootName)
    {
        if (string.IsNullOrEmpty(rootName)) return "";
        var m = RomanTail.Match(rootName);
        return m.Success ? rootName[..m.Index].TrimEnd() : rootName;
    }

    public static WeaponTreeIndex Build(IEnumerable<WeaponDto> weapons)
    {
        var list = weapons as IReadOnlyList<WeaponDto> ?? weapons.ToList();

        var byName = new Dictionary<string, WeaponDto>(StringComparer.Ordinal);
        foreach (var w in list) byName[w.Name] = w;

        // 1) 每把武器归到哪个素材家族：先认 kiranico 的「XX衍生」分组，没有的再用素材分类兜底
        var classifier = new Classifier(byName);
        var official = OfficialFamilies.Value;
        var familyOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var w in list)
            familyOf[w.Name] = official.TryGetValue(w.Name, out var fam) ? fam : classifier.FamilyOf(w);

        // 2) 同类型 + 同家族归成一条衍生
        var groups = new Dictionary<(string Type, string Family), List<WeaponDto>>();
        foreach (var w in list)
        {
            var key = (w.TypeCn, familyOf[w.Name]);
            if (!groups.TryGetValue(key, out var bag)) groups[key] = bag = new List<WeaponDto>();
            bag.Add(w);
        }

        var trees = new List<WeaponTree>(groups.Count);
        var byWeapon = new Dictionary<string, WeaponTree>(StringComparer.Ordinal);

        foreach (var ((typeCn, family), members) in groups)
        {
            var names = new HashSet<string>(members.Select(m => m.Name), StringComparer.Ordinal);
            var children = new Dictionary<string, List<WeaponDto>>(StringComparer.Ordinal);
            var roots = new List<WeaponDto>();
            foreach (var w in members)
            {
                // 前置在同一家族里才算强化链上的一环；前置在别的家族（比如斩龙弓I 的前置是巨牛大弓I）就另起一条链
                if (!string.IsNullOrWhiteSpace(w.Predecessor)
                    && w.Predecessor != w.Name
                    && names.Contains(w.Predecessor))
                {
                    if (!children.TryGetValue(w.Predecessor, out var bag))
                        children[w.Predecessor] = bag = new List<WeaponDto>();
                    bag.Add(w);
                }
                else
                {
                    roots.Add(w);
                }
            }

            SortWeapons(roots);
            foreach (var bag in children.Values) SortWeapons(bag);

            var stages = new List<WeaponStage>();
            var onPath = new HashSet<string>(StringComparer.Ordinal);
            var rootNames = new List<string>();

            foreach (var root in roots)
            {
                int before = stages.Count;
                Walk(root, 0, false);
                if (stages.Count > before) rootNames.Add(root.Name);
            }

            // 兜底：数据里自相成环的武器没有根（roots 为空），单独当根收进来，避免整组消失
            if (stages.Count == 0)
            {
                foreach (var w in members.OrderBy(m => m.Rarity).ThenBy(m => m.Attack).ThenBy(m => m.Name, StringComparer.Ordinal))
                {
                    int before = stages.Count;
                    Walk(w, 0, false);
                    if (stages.Count > before) rootNames.Add(w.Name);
                }
            }

            if (stages.Count == 0) continue;

            void Walk(WeaponDto w, int depth, bool branchStart)
            {
                if (depth > MaxDepth || !onPath.Add(w.Name)) return;

                int indent = Math.Min(depth, MaxIndent);
                string pad = string.Concat(Enumerable.Repeat(Pad, indent));
                string mark = branchStart ? "└ " : "";
                string info = $"R{w.Rarity} · 攻 {w.Attack}" + (w.Slots.Count > 0 ? $" · 槽 {w.SlotText}" : "");
                stages.Add(new WeaponStage
                {
                    Weapon = w,
                    Depth = depth,
                    Indent = indent,
                    IsBranchStart = branchStart,
                    Name = w.Name,
                    Info = info,
                    Label = $"{pad}{mark}{w.Name} · {info}",
                });

                if (children.TryGetValue(w.Name, out var kids))
                {
                    for (int i = 0; i < kids.Count; i++)
                        Walk(kids[i], depth + 1, branchStart: i > 0);
                }
                onPath.Remove(w.Name);
            }

            string display = family.EndsWith("衍生", StringComparison.Ordinal) ? family : family + "衍生";
            var tree = new WeaponTree
            {
                TypeCn = typeCn,
                RootName = rootNames.Count > 0 ? rootNames[0] : stages[0].Name,
                RootNames = rootNames,
                Name = display,
                Stages = stages,
            };
            trees.Add(tree);
            foreach (var s in stages) byWeapon[s.Weapon.Name] = tree;
        }

        var typeRank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < TypeOrder.Count; i++) typeRank[TypeOrder[i]] = i;
        trees.Sort((a, b) =>
        {
            int ra = typeRank.TryGetValue(a.TypeCn, out int ia) ? ia : 99;
            int rb = typeRank.TryGetValue(b.TypeCn, out int ib) ? ib : 99;
            if (ra != rb) return ra.CompareTo(rb);
            // 同类型里：真衍生（多把）在前，单件武器在后；再按最高稀有度、数量
            if ((a.Count > 1) != (b.Count > 1)) return a.Count > 1 ? -1 : 1;
            if (a.MaxRarity != b.MaxRarity) return b.MaxRarity.CompareTo(a.MaxRarity);
            if (a.Count != b.Count) return b.Count.CompareTo(a.Count);
            return string.CompareOrdinal(a.Name, b.Name);
        });

        return new WeaponTreeIndex(trees, byWeapon);
    }

    private static void SortWeapons(List<WeaponDto> bag) =>
        bag.Sort((a, b) =>
        {
            if (a.Rarity != b.Rarity) return a.Rarity.CompareTo(b.Rarity);
            if (a.Attack != b.Attack) return a.Attack.CompareTo(b.Attack);
            return string.CompareOrdinal(a.Name, b.Name);
        });

    /// <summary>
    /// 家族判定：一把武器的素材来自哪只怪 / 哪类通用素材。
    /// 规则优先级（从强到弱）：
    /// 1. 命名里写死了出处的特殊武器：金色的/铠罗/皇金 → 绚辉龙，赤龙 → 冥赤龙，防卫队、破坏歼灭、断灭崩坏；
    /// 2. 前置在同一/不同家族时的接续与「另起炉灶」判断：
    ///    - 武器核心名里写着别的怪物名（斩龙弓I、轰龙弓I）→ 按名字换家族；
    ///    - 素材被另一只怪压倒性主导（≥80% 数量、≥2 种素材）→ 换家族；
    /// 3. 没有怪物线索时：看前置继承（矿石/骨/斗技场/活动/其他这类通用家族可以继承），
    ///    否则按素材里的硬币 / 票 / 矿石 / 骨 归到通用家族。
    /// </summary>
    private sealed class Classifier
    {
        private readonly Dictionary<string, WeaponDto> _byName;
        private readonly Dictionary<string, string> _memo = new(StringComparer.Ordinal);
        private readonly HashSet<string> _visiting = new(StringComparer.Ordinal);

        public Classifier(Dictionary<string, WeaponDto> byName) => _byName = byName;

        public string FamilyOf(WeaponDto w)
        {
            if (_memo.TryGetValue(w.Name, out var cached)) return cached;
            if (!_visiting.Add(w.Name)) return "其他衍生";   // 前置成环的脏数据

            string fam = Decide(w);
            _visiting.Remove(w.Name);
            _memo[w.Name] = fam;
            return fam;
        }

        private string Decide(WeaponDto w)
        {
            string n = w.Name;

            // 1) 命名写死出处
            if (Regex.IsMatch(n, "^金色的|^铠罗|^皇金")) return "绚辉龙";
            if (Regex.IsMatch(n, "^赤龙")) return "冥赤龙";
            if (n.Contains("防卫队", StringComparison.Ordinal)) return "防卫队衍生";
            if (Regex.IsMatch(n, "^破坏歼灭")) return "灭尽龙";
            if (Regex.IsMatch(n, "^断灭崩坏")) return "黑龙";

            // 前置
            WeaponDto? pred = null;
            if (!string.IsNullOrWhiteSpace(w.Predecessor)
                && w.Predecessor != w.Name
                && _byName.TryGetValue(w.Predecessor, out var p)
                && p.TypeCn == w.TypeCn)
            {
                pred = p;
            }
            string? predFam = pred != null ? FamilyOf(pred) : null;
            bool predGeneric = predFam != null && predFam.EndsWith("衍生", StringComparison.Ordinal);
            bool predMonster = predFam != null && !predGeneric;

            // 素材（能直接做的看制作素材，升级武器看本次强化素材）
            var mats = w.Materials.Count > 0 ? w.Materials : w.UpgradeMaterials;
            var dom = Dominant(mats);
            string? matFam = dom?.Family;
            double share = dom?.Share ?? 0;
            int items = dom?.Items ?? 0;

            // 核心名：去掉「· 后缀」「【后缀】」后剩下的主体
            string core = CoreName(n);
            string? nameFam = MatchFamily(core);

            if (predMonster)
            {
                if (matFam != null && matFam != predFam)
                {
                    if (nameFam == matFam) return matFam;                                   // 斩龙弓I：名字和素材都指向斩龙
                    if (nameFam == null && share >= 0.8 && items >= 2) return matFam;       // 水螅·浮浪：素材几乎全是溟波龙
                }
                return predFam!;
            }

            if (matFam != null)
            {
                if (nameFam != null && nameFam != matFam)
                    return share >= 0.5 ? matFam : nameFam;                                 // 爆锤角弓：素材是角龙 → 归角龙
                if (share >= 0.6 && items >= 2) return matFam;
                if (nameFam == matFam) return matFam;
            }

            if (nameFam != null) return nameFam;
            if (predGeneric) return predFam!;
            return GenericClass(w, mats);
        }

        private readonly record struct Dominance(string Family, double Share, int Items);

        /// <summary>素材里带怪物名的那些，按数量算谁占主导（竞技场硬币、票券不算）。</summary>
        private static Dominance? Dominant(IReadOnlyList<MaterialDto> mats)
        {
            if (mats.Count == 0) return null;
            var qty = new Dictionary<string, int>(StringComparer.Ordinal);
            var items = new Dictionary<string, int>(StringComparer.Ordinal);
            var order = new List<string>();
            int total = 0;
            foreach (var m in mats)
            {
                if (m.Name.Contains("硬币", StringComparison.Ordinal)) continue;
                string? fam = MatchFamily(m.Name);
                if (fam == null) continue;
                total += Math.Max(1, m.Qty);
                if (!qty.ContainsKey(fam))
                {
                    qty[fam] = 0;
                    items[fam] = 0;
                    order.Add(fam);
                }
                qty[fam] += Math.Max(1, m.Qty);
                items[fam]++;
            }
            if (total == 0) return null;

            string top = order[0];
            foreach (var f in order)
                if (qty[f] > qty[top]) top = f;
            return new Dominance(top, (double)qty[top] / total, items[top]);
        }

        private static string GenericClass(WeaponDto w, IReadOnlyList<MaterialDto> mats)
        {
            if (w.Name.Contains("防卫队", StringComparison.Ordinal)) return "防卫队衍生";
            var all = string.Join("|", mats.Select(m => m.Name));

            if (all.Contains("硬币", StringComparison.Ordinal)) return "斗技场衍生";
            if (all.Contains("票", StringComparison.Ordinal) || all.Contains("之证", StringComparison.Ordinal)) return "活动衍生";
            if (Regex.IsMatch(all, "龙脉结晶|铁矿石|大地结晶|燕雀石|辉龙石|灵鹤石|白鸠石|光水晶|深海结晶|纯水晶|绯鸢石|云鸠石|渊水晶|雪光金属|狱炎石|矿"))
                return "矿石素材衍生";
            if (all.Contains('骨') || w.Name.Contains('骨')) return "骨素材衍生";
            if (w.Name.Contains("公会", StringComparison.Ordinal)) return "活动衍生";
            return "其他衍生";
        }
    }

    /// <summary>核心名：遇到「· 后缀」「【后缀】」就截断（皇后弓·冥灯 → 皇后弓）。</summary>
    private static string CoreName(string name)
    {
        int idx = name.IndexOfAny(new[] { '·', '【', '［' });
        return idx > 0 ? name[..idx] : name;
    }

    /// <summary>在一段文本里找怪物家族名（长词优先）。</summary>
    private static string? MatchFamily(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        foreach (var k in KeywordsByLength)
            if (text.Contains(k, StringComparison.Ordinal))
                return KeywordFamily[k];
        return null;
    }
}