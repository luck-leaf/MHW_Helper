using System;
using System.Collections.Generic;
using System.Linq;

namespace MhwSave.Core.Loadout;

// ═══════════════════════════════════════════════════════════════
//  配装计算的数据模型
//  ── 输入：目标技能 + 武器 + 护石 + 珠子库存
//  ── 输出：5 件防具 + 珠子镶嵌 + 最终技能达成表
//  约束来源：防具件固有技能与槽位、武器槽位、护石技能、
//            装饰品槽位需求与每颗珠子的词条（均已离线内嵌）
// ═══════════════════════════════════════════════════════════════

/// <summary>
/// 目标技能的达成强度。
/// <para>Must = 必须达成：达不到就不算合格方案，求解器直接丢掉这套（全都达不到时才放宽）。</para>
/// <para>Want = 尽量达成：越优先的目标越不容许差一级，但缺了也不否决。</para>
/// <para>Bonus = 加分：有了最好，没有也不影响；只作为同等条件下的加分项。</para>
/// </summary>
public enum GoalTier
{
    Must = 0,
    Want = 1,
    Bonus = 2,
}

/// <summary>
/// 一个目标技能：技能名 + 期望等级 + 档位 + 档内优先级。
/// 档位决定「达不成会怎样」（否决 / 扣分 / 无所谓），
/// 档内 Priority 决定「同为尽量达成时先满足谁」。
/// </summary>
public sealed record SkillGoal(string Skill, int Level, int Priority = 0, GoalTier Tier = GoalTier.Want);

/// <summary>
/// 配装取向：技能等级主要由谁来凑。
/// </summary>
public enum LoadoutMode
{
    /// <summary>装备优先：尽量让防具自带技能覆盖目标，珠子只补差额（省珠子、少占孔）。</summary>
    GearFirst = 0,

    /// <summary>珠子优先：优先挑孔多、槽大的通用件，技能尽量靠库存珠子凑（装备没做出来也能配）。</summary>
    DecoFirst = 1,
}

/// <summary>配装求解参数。</summary>
public sealed class LoadoutOptions
{
    /// <summary>技能主要靠装备还是靠珠子凑。默认装备优先。</summary>
    public LoadoutMode Mode { get; init; } = LoadoutMode.GearFirst;

    /// <summary>指定武器名；空表示不限（只用其槽位，不限时按 0 槽处理）。</summary>
    public string? WeaponName { get; init; }

    /// <summary>指定护石名；空表示自动挑（按目标技能覆盖度选前若干个逐一求解）。</summary>
    public string? CharmName { get; init; }

    /// <summary>
    /// 排除词条：这些技能不允许出现在最终配装里。
    /// 命中即整件否决 —— 防具件自带该技能就不选、珠子带该技能就不插、护石带该技能就不选；
    /// 套装技能名也一并匹配（排除某套装技能就不会穿触发它的那套）。
    /// </summary>
    public IReadOnlySet<string> ExcludedSkills { get; init; } = new HashSet<string>();

    /// <summary>true = 只用当前角色库存里的珠子；false = 视为珠子无限（用于看"理想配装"）。</summary>
    public bool UseOnlyOwnedDecorations { get; init; } = true;

    /// <summary>珠子库存：装饰品 id → 持有数量。仅在 UseOnlyOwnedDecorations 为 true 时使用。</summary>
    public IReadOnlyDictionary<int, int> DecorationStock { get; init; } = new Dictionary<int, int>();

    /// <summary>最多返回几套方案。</summary>
    public int MaxResults { get; init; } = 12;

    /// <summary>每个部位最多保留多少个候选件（去重排序后截断，控制搜索规模）。</summary>
    public int MaxPiecesPerPart { get; init; } = 46;

    /// <summary>
    /// 总时间预算（毫秒）。**0 = 不限**：一路穷举完，给的是这套候选池与评分口径下的最优解。
    /// 界面默认 0（配合「停止计算」按钮）；诊断工具可以给一个小值只求快。
    /// </summary>
    public int TimeBudgetMs { get; init; }

    /// <summary>
    /// 搜索节点上限。**0 = 不限**（只受时间和取消控制）。
    /// 设了值就是「跑到这么多节点就交差」，用于诊断/回归时固定耗时。
    /// </summary>
    public int NodeLimit { get; init; }

    /// <summary>
    /// 可用防具的最高稀有度（含）。按「当前解锁进度」给上限，超过的一律不进候选。
    /// 12 = 不限（默认）。
    /// </summary>
    public int MaxArmorRarity { get; init; } = 12;

    /// <summary>
    /// 防具的稀有度下限（含）。0 = 自动：MaxArmorRarity 在 1..11 时取 MaxArmorRarity − 1
    /// （当前进度阶段 + 低一级），否则 1（不限）。
    /// 搜索先用下限以上的件；连必须档都凑不出时，自动放宽到全部稀有度再搜一遍。
    /// </summary>
    public int MinArmorRarity { get; init; }

    /// <summary>可用护石的最高稀有度（含）。12 = 不限。</summary>
    public int MaxCharmRarity { get; init; } = 12;

    /// <summary>
    /// 可用防具白名单（件名）。非 null 时只有名单里的件进候选 ——
    /// 「按存档解锁」就是把加工屋解锁位图换算出来的件名集合传进来。
    /// </summary>
    public IReadOnlySet<string>? CraftableArmor { get; init; }

    /// <summary>可用护石白名单（护石名）。null = 不限。</summary>
    public IReadOnlySet<string>? CraftableCharms { get; init; }

    /// <summary>
    /// 排除装备：这些防具 / 护石名一律不进候选。
    /// 用于「票券装备虽然解锁了但现在做不出来」「就是不想穿某件」这类临时剔除，
    /// 语义与排除词条并列 —— 一个排技能，一个排件。
    /// </summary>
    public IReadOnlySet<string>? ExcludedPieces { get; init; }

    /// <summary>
    /// 详细日志目录。非空时本次求解会在该目录写一个 loadout_*.log，记录输入、候选池、各遍搜索状态和最终方案；
    /// 空 = 关闭详细日志。日志写入失败不会影响求解本身。
    /// </summary>
    public string? DetailedLogDirectory { get; init; }

    /// <summary>写进详细日志头部的排查上下文（触发方式、存档路径、角色、库存来源等）。</summary>
    public IReadOnlyDictionary<string, string>? DetailedLogContext { get; init; }
}

/// <summary>方案里的一件防具。</summary>
public sealed class LoadoutPiece
{
    public string Part { get; init; } = "";
    public string PartCn { get; init; } = "";
    public string Name { get; init; } = "";
    public int Defense { get; init; }
    public string SlotText { get; init; } = "—";
    public string SkillText { get; init; } = "—";
    /// <summary>所属套装名，如「蛮颚龙阿尔法」。</summary>
    public string SetName { get; init; } = "";
    /// <summary>该套装提供的套装技能中文名，没有则为空。</summary>
    public string BonusName { get; init; } = "";
}

/// <summary>方案里被触发的一个套装技能。</summary>
public sealed class SetBonusHit
{
    public string Name { get; init; } = "";
    /// <summary>穿了几件该系列（α/β/γ 混穿累加）。</summary>
    public int Pieces { get; init; }
    public int Level { get; init; }
    /// <summary>该套装技能的最高档等级。</summary>
    public int MaxLevel { get; init; }
    /// <summary>下一次升档需要几件，0 表示已满档。</summary>
    public int NextPieces { get; init; }
    public string Desc { get; init; } = "";

    /// <summary>如「攻击 Lv4 · 3 件（满档）」或「攻击 Lv4 · 3 件（5 件可升 Lv5）」。</summary>
    public string Text => NextPieces > 0
        ? $"{Name} Lv{Level}（{Pieces} 件 / {NextPieces} 件升 Lv{Level + 1}）"
        : $"{Name} Lv{Level}（{Pieces} 件·满档）";
}

/// <summary>一条珠子镶嵌记录。</summary>
public sealed class DecoAssignment
{
    /// <summary>装在哪件装备上（防具名 / 武器名）。</summary>
    public string HostName { get; init; } = "";
    public int SlotLevel { get; init; }
    /// <summary>这颗珠子自身要求的孔位等级（≤ SlotLevel；高孔插低珠时会产生槽位浪费）。</summary>
    public int DecoSlotLevel { get; init; }
    public string DecoName { get; init; } = "";
    public string GainText { get; init; } = "";
    /// <summary>true = 库存里没有这颗（仅「不限库存」模式下可能出现）。</summary>
    public bool Missing { get; init; }

    public string Line => $"【槽{SlotLevel}】{DecoName}";
}

/// <summary>某个目标技能的最终达成情况。</summary>
public sealed class SkillAchievement
{
    public string Name { get; init; } = "";
    public int Level { get; init; }
    public int Target { get; init; }
    /// <summary>这一项是必须 / 尽量 / 加分。</summary>
    public GoalTier Tier { get; init; } = GoalTier.Want;
    /// <summary>true = 这是套装技能（靠穿同系列件数触发，不靠珠子和件固有技能）。</summary>
    public bool IsSetBonus { get; init; }

    /// <summary>装备侧（防具 + 护石 + 武器，或套装技能）贡献的等级。</summary>
    public int GearLevel { get; init; }

    /// <summary>珠子补上的等级。</summary>
    public int DecoLevel { get; init; }

    public bool Met => Level >= Target;

    /// <summary>加分档不写「/目标」——它本来就不是必须凑满的东西。</summary>
    public string Text => Met || Tier == GoalTier.Bonus ? $"{Name} Lv{Level}" : $"{Name} Lv{Level}/{Target}";

    /// <summary>装备侧那一条，如「看破 Lv4」。</summary>
    public string GearText => $"{Name} Lv{GearLevel}";

    /// <summary>珠子侧那一条，如「看破 +3」。</summary>
    public string DecoText => $"{Name} +{DecoLevel}";
}

/// <summary>一套完整配装。</summary>
public sealed class LoadoutResult
{
    public string WeaponName { get; init; } = "";
    public string CharmName { get; init; } = "—";

    /// <summary>
    /// 护石在这套方案里实际补上的目标等级。护石是最后一步才挑的：
    /// 装备和珠子已经把目标填满时它是 0（戴着也没用到），缺几级它补几级。
    /// </summary>
    public int CharmGain { get; init; }
    public IReadOnlyList<LoadoutPiece> Pieces { get; init; } = Array.Empty<LoadoutPiece>();
    public IReadOnlyList<DecoAssignment> Decorations { get; init; } = Array.Empty<DecoAssignment>();
    public IReadOnlyList<SkillAchievement> Skills { get; init; } = Array.Empty<SkillAchievement>();
    public int Defense { get; init; }

    /// <summary>这套配装触发的套装技能（含未被设为目标、白拿的）。</summary>
    public IReadOnlyList<SetBonusHit> SetBonusHits { get; init; } = Array.Empty<SetBonusHit>();

    /// <summary>没插珠子的孔位等级（含武器槽），已降序。</summary>
    public IReadOnlyList<int> EmptySlots { get; init; } = Array.Empty<int>();

    /// <summary>全部孔位等级（含已插与空着的），已降序。</summary>
    public IReadOnlyList<int> AllSlots { get; init; } = Array.Empty<int>();

    /// <summary>这套方案是装备优先还是珠子优先算出来的（决定最后一级排序方向）。</summary>
    public LoadoutMode Mode { get; init; } = LoadoutMode.GearFirst;

    /// <summary>目标技能里由「防具 + 护石 + 武器」贡献的等级和。</summary>
    public int GearLevelSum { get; init; }

    /// <summary>目标技能里由珠子贡献的等级和。</summary>
    public int DecoLevelSum { get; init; }

    /// <summary>技能来自哪边的一句话说明，如「装备 12 级 / 珠子 3 级」。</summary>
    public string SourceLine => $"装备 {GearLevelSum} 级 / 珠子 {DecoLevelSum} 级";

    /// <summary>
    /// 装备侧（防具 + 护石 + 武器）自带、但目标里没有的技能等级之和。
    /// 这些词条穿上纯属搭头，珠子优先时要挑浪费少的。
    /// </summary>
    public int GearWaste { get; init; }

    /// <summary>
    /// 珠子侧浪费掉的等级：目标词条补过头 + 珠子带的、目标外的词条。
    /// 孔位有限，同样达成的方案里这个越小越好。
    /// </summary>
    public int DecoWaste { get; init; }

    /// <summary>
    /// 槽位浪费：高等级孔插了低等级珠时，孔位等级 − 珠子需求等级 的累计值。
    /// 例如 3 级槽插一颗【1】珠记 2，2 级槽插【1】珠记 1。空孔另由 EmptySlots 统计。
    /// </summary>
    public int SlotWaste { get; init; }

    /// <summary>主列表里作为「低槽位浪费」备选方案展示时的标签；普通方案为空。</summary>
    public string AltTag { get; set; } = "";

    /// <summary>按处理顺序排列的达成等级（必须档 → 尽量档 → 加分档）。</summary>
    public IReadOnlyList<int> PriorityLevels { get; init; } = Array.Empty<int>();

    /// <summary>按处理顺序排列的期望等级，和 PriorityLevels 一一对应。</summary>
    public IReadOnlyList<int> PriorityTargets { get; init; } = Array.Empty<int>();

    /// <summary>「必须达成」档的达成等级，顺序即档内优先级。</summary>
    public IReadOnlyList<int> MustLevels { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> MustTargets { get; init; } = Array.Empty<int>();

    /// <summary>「尽量达成」档的达成等级，顺序即档内优先级。</summary>
    public IReadOnlyList<int> WantLevels { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> WantTargets { get; init; } = Array.Empty<int>();

    /// <summary>必须档有几项没达成（>0 就是不合格方案，正常情况求解器已筛掉）。</summary>
    public int MustUnmet
    {
        get
        {
            int k = 0;
            for (int i = 0; i < MustLevels.Count && i < MustTargets.Count; i++)
                if (MustLevels[i] < MustTargets[i]) k++;
            return k;
        }
    }

    /// <summary>尽量档有几项没达成。</summary>
    public int WantUnmet
    {
        get
        {
            int k = 0;
            for (int i = 0; i < WantLevels.Count && i < WantTargets.Count; i++)
                if (WantLevels[i] < WantTargets[i]) k++;
            return k;
        }
    }

    /// <summary>必须档全部达成 = 这套方案合格。</summary>
    public bool MustOk => MustUnmet == 0;

    /// <summary>加分档拿到了多少级（封顶到目标，不鼓励为一个加分堆满）。</summary>
    public int BonusAchieved => Skills.Where(s => s.Tier == GoalTier.Bonus)
                                      .Sum(s => Math.Min(s.Level, s.Target));

    /// <summary>最高优先级的那一项目标是否达成。</summary>
    public bool TopGoalMet => PriorityLevels.Count == 0 || PriorityLevels[0] >= PriorityTargets[0];

    /// <summary>达成度摘要，如「看破 7/7 · 攻击 5/5」。</summary>
    public string PriorityLine => string.Join(" · ", Skills.Select(s => $"{s.Name} {s.Level}/{s.Target}"));

    /// <summary>必须档全达成（旧语义的主目标达成，保留给调用方）。</summary>
    public bool TopMet => MustOk;

    /// <summary>必须档 + 尽量档里没达成的项数（加分不算缺）。</summary>
    public int UnmetSkills => Skills.Count(s => !s.Met && s.Tier != GoalTier.Bonus);

    /// <summary>必须档 + 尽量档还差多少级（加分不算缺）。</summary>
    public int UnmetLevels => Skills.Where(s => s.Tier != GoalTier.Bonus)
                                    .Sum(s => Math.Max(0, s.Target - s.Level));

    /// <summary>
    /// 必须档 + 尽量档超出目标的原始等级（白堆的部分，加分堆多了不算浪费）。
    /// 按「装备 + 护石 + 珠子的原始等级」统计，所以即使某个技能因为未解锁上限被截回基础值，
    /// 装备多堆出来的等级仍会被识别成浪费。
    /// </summary>
    public int Overflow { get; init; }

    public int DecoCount => Decorations.Count;
    public bool FullyMet => UnmetSkills == 0;

    /// <summary>方案卡右上角那枚标签。</summary>
    public string BadgeText => MustUnmet > 0
        ? (MustUnmet == MustLevels.Count ? "必须档全未达成" : "必须档未达成")
        : (FullyMet ? "全部达成" : "必须达成");

    /// <summary>触发的套装技能等级之和，作为「白拿收益」参与排序。</summary>
    public int BonusSum => SetBonusHits.Sum(b => b.Level);

    /// <summary>空孔位说明，如「空 4级×1、2级×2」，全插满则为「孔位全用满」。</summary>
    public string EmptySlotText
    {
        get
        {
            if (AllSlots.Count == 0) return "本套没有装饰品孔位";
            if (EmptySlots.Count == 0) return $"孔位全用满（共 {AllSlots.Count} 个）";
            var groups = EmptySlots.GroupBy(l => l).OrderByDescending(g => g.Key)
                .Select(g => $"{g.Key}级×{g.Count()}");
            return $"空 {string.Join("、", groups)}（已用 {Decorations.Count} / 共 {AllSlots.Count} 个）";
        }
    }

    /// <summary>孔位占用概览，如「4-4-3-2-2-1」。</summary>
    public string SlotText => AllSlots.Count == 0 ? "—" : string.Join("-", AllSlots);

    /// <summary>空孔等级之和：4 级孔空着比 1 级孔空着浪费得多，珠子优先时按它挑装备。</summary>
    public int EmptySlotLevels => EmptySlots.Sum();

    /// <summary>套装技能行，如「攻击 Lv4（3 件/5 件升 Lv5）· 挑战者 Lv2（2 件·满档）」。</summary>
    public string BonusLine => SetBonusHits.Count == 0
        ? "无套装技能"
        : string.Join(" · ", SetBonusHits.Select(b => b.Text));

    /// <summary>五件防具的「部位 名称」串。</summary>
    public string PieceLine => string.Join(" · ", Pieces.Select(p => $"{p.PartCn} {p.Name}"));

    /// <summary>整套方案的技能总览（达标在前）。</summary>
    public string SkillLine => string.Join("  ", Skills.OrderByDescending(s => s.Met).Select(s => s.Text));

    /// <summary>
    /// 上限解锁（极意）的说明，一行一项：解锁成功写清是哪套技能撑开的，
    /// 解锁失败写清为什么只能按基础值算。空 = 方案里没有涉及极意的目标。
    /// </summary>
    public List<string> CapNotes { get; set; } = new();

    /// <summary>因方案凑不出极意而被截断的目标项数（0 = 没有截断）。</summary>
    public int CapLocked { get; set; }

    public string CapNoteText => CapNotes.Count == 0 ? "" : string.Join("\n", CapNotes);

    public string Headline => FullyMet
        ? $"目标全达成 · 防御 {Defense} · 珠子 {DecoCount} 颗"
        : $"必须缺 {MustUnmet} 项 / 尽量缺 {WantUnmet} 项 · 防御 {Defense} · 珠子 {DecoCount} 颗";

    /// <summary>
    /// 方案排序：必须档 → 溢出/上限损失 → 尽量档 → 加分收益，最后才比防御与来源。
    /// 必须档按「未达成数」先筛，未达成的越少越好；
    /// 必须档都达成后，先排除「装备堆过实际生效上限、白浪费等级」的组合，再比尽量档拿到了多少；
    /// 尽量档逐项比有效等级（封顶到目标），前面的目标压倒后面；
    /// 加分档不按字典序，改按拿到的等级总和（多拿一项就是多一分）。
    /// </summary>
    public static int Compare(LoadoutResult a, LoadoutResult b)
    {
        int c = CompareMust(a, b);
        if (c != 0) return c;
        return CompareRemaining(a, b);
    }

    /// <summary>
    /// 「低槽位浪费」备选排序：必须档与溢出仍优先，其次直接比槽位浪费（小→大），
    /// 浪费相同时再按普通排序。用于在结果里保留一套不浪费高级槽的方案，
    /// 同时不挤掉按目标顺序严格排出的原方案。
    /// </summary>
    public static int CompareSlotFit(LoadoutResult a, LoadoutResult b)
    {
        int c = CompareMust(a, b);
        if (c != 0) return c;
        c = a.SlotWaste.CompareTo(b.SlotWaste);
        if (c != 0) return c;
        return CompareRemaining(a, b);
    }

    /// <summary>必须档与溢出前缀：做任何取舍前都不能牺牲的硬条件。</summary>
    static int CompareMust(LoadoutResult a, LoadoutResult b)
    {
        // ① 必须档：达不到的项数少的优先（正常为 0，因为求解器已过滤）
        int c = a.MustUnmet.CompareTo(b.MustUnmet);
        if (c != 0) return c;

        // ② 必须档逐项：同一档里差多少级也要区分
        c = CompareTier(a.MustLevels, a.MustTargets, b.MustLevels, b.MustTargets);
        if (c != 0) return c;

        // ③ 上限被卡住的项数：同样是「必须全达成」，极意没凑出来那套实际亏等级
        c = a.CapLocked.CompareTo(b.CapLocked);
        if (c != 0) return c;

        // ④ 溢出就是白堆的等级：目标 Lv5 配到 Lv7、或未解锁上限时堆到 Lv4 被截回 Lv3，
        // 都等于占着部位和珠子没换到别的东西。放在尽量档之前，避免为了凑一项尽量目标
        // 去选明显浪费装备的组合（宁可把这项尽量降一级，也不穿废件）。
        return a.Overflow.CompareTo(b.Overflow);
    }

    /// <summary>必须档之后按普通排序口径比较剩余项。</summary>
    static int CompareRemaining(LoadoutResult a, LoadoutResult b)
    {
        // ⑤ 尽量档逐项：档内顺序就是「先凑谁」
        int c = CompareTier(a.WantLevels, a.WantTargets, b.WantLevels, b.WantTargets);
        if (c != 0) return c;

        // ⑥ 加分档：拿到的等级总和，多者优先
        c = b.BonusAchieved.CompareTo(a.BonusAchieved);
        if (c != 0) return c;

        // ⑦ 珠子插得干净：白占孔位的等级（补过头 + 目标外词条）少的优先。
        // 排在防御之前 —— 「用两颗半浪费的珠凑出同样技能」不该比「一颗双命中珠」更优。
        c = a.DecoWaste.CompareTo(b.DecoWaste);
        if (c != 0) return c;

        // 同样达成下，高槽插低珠的等级差越少越好
        c = a.SlotWaste.CompareTo(b.SlotWaste);
        if (c != 0) return c;

        // ⑧ 珠子优先时，先把「技能靠珠子凑」这条落实：珠子贡献的等级多的方案优先，
        // 珠子贡献一样多，再挑装备白带的词条少的（别为了一点孔位穿满昏厥耐性）。
        // 放在防御之前，否则永远是防御最高的那套赢，词条浪费多大都轮不到它说话。
        if (a.Mode == LoadoutMode.DecoFirst || b.Mode == LoadoutMode.DecoFirst)
        {
            c = b.DecoLevelSum.CompareTo(a.DecoLevelSum);
            if (c != 0) return c;

            // 珠子优先的孔位要求「够用」而不是「越多越好」：
            // 珠子只规划了 4 个孔，穿一身 4-4-4 空着十几个孔就是白挑孔多的件。
            // 按空孔等级之和比（4 级孔空着最浪费），并且排在装备搭头之前 ——
            // 否则「衣服多带两个没用的词条」会压过「孔位刚好」。
            c = a.EmptySlotLevels.CompareTo(b.EmptySlotLevels);
            if (c != 0) return c;

            c = a.GearWaste.CompareTo(b.GearWaste);
            if (c != 0) return c;
        }

        // 防御是硬指标，先比；只有防御打平时，白拿的套装技能多的才算更好
        c = b.Defense.CompareTo(a.Defense);
        if (c != 0) return c;
        c = b.BonusSum.CompareTo(a.BonusSum);
        if (c != 0) return c;

        // 最后一级看取向：装备优先的挑「装备自带技能多、珠子用得少」的。
        c = b.GearLevelSum.CompareTo(a.GearLevelSum);
        if (c != 0) return c;
        return a.DecoCount.CompareTo(b.DecoCount);
    }

    /// <summary>同一档里逐项比「有效达成等级」（封顶到目标，超出不额外加分）。</summary>
    static int CompareTier(IReadOnlyList<int> la, IReadOnlyList<int> ta,
                           IReadOnlyList<int> lb, IReadOnlyList<int> tb)
    {
        int k = Math.Min(la.Count, lb.Count);
        for (int i = 0; i < k; i++)
        {
            int va = Math.Min(la[i], i < ta.Count ? ta[i] : la[i]);
            int vb = Math.Min(lb[i], i < tb.Count ? tb[i] : lb[i]);
            int c = vb.CompareTo(va);      // 等级高者优先
            if (c != 0) return c;
        }
        return 0;
    }
}

/// <summary>一次求解的完整结果。</summary>
public sealed class LoadoutReport
{
    public IReadOnlyList<SkillGoal> Goals { get; init; } = Array.Empty<SkillGoal>();
    public IReadOnlyList<LoadoutResult> Results { get; init; } = Array.Empty<LoadoutResult>();
    public int ElapsedMs { get; init; }
    public int ExploredNodes { get; init; }

    /// <summary>true = 被时间/节点上限截断（结果可能不是最优）。</summary>
    public bool TimedOut { get; init; }

    /// <summary>true = 用户点了「停止计算」。</summary>
    public bool Cancelled { get; init; }

    /// <summary>true = 搜索提前收敛了（连续很长一段没找到更好的方案），结果与穷举到底等价使用。</summary>
    public bool Converged { get; init; }

    /// <summary>true = 把所有组合都搜完了，结果是这套候选池下的最优解。</summary>
    public bool Exhausted { get; init; }

    public string Note { get; init; } = "";
    public bool HasResults => Results.Count > 0;
}

/// <summary>搜索进度（用于界面的加载动画与数字）。</summary>
public readonly record struct LoadoutProgress(long Nodes, int Found, long ElapsedMs, int Pass);
