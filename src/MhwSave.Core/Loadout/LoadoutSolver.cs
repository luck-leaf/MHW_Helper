using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MhwSave.Core.Loadout;

/// <summary>
/// 配装求解器。
///
/// 思路：5 个部位做深度优先搜索，每个部位只在「对目标技能有贡献」或「带装饰品槽」的件里挑，
/// 用「剩余部位理论上还能补多少级」做上界剪枝；凑齐五件后，把武器槽 + 五件槽汇成槽位池，
/// 回填珠子把缺口补齐。技能等级用 4 bit 打包进一个 long（最多 16 项目标），搜索过程中只做整数加法。
///
/// 另外维护「每个套装穿了几件」的计数：套装技能（系列技能）不写在防具件上，
/// 而是同系列件数达到门槛才触发，α/β/γ 混穿累加，所以只能到叶子节点才能结算。
/// </summary>
public static class LoadoutSolver
{
    static readonly string[] Parts = { "head", "chest", "arms", "waist", "legs" };
    static readonly string[] PartsCn = { "头", "胸", "腕", "腰", "腿" };
    const int Bits = 4;
    const int Mask = 0xF;

    /// <summary>目标技能上限：4 bit × 16 项 = 64 bit，正好塞满一个 long。</summary>
    const int MaxGoals = 16;

    // ── 打包工具：每个技能占 4 bit，等级上限 15 ──
    static int Lv(long pack, int g) => (int)((pack >> (g * Bits)) & Mask);
    static long Step(int g, int n) => (long)n << (g * Bits);

    /// <summary>按方案排名比较（Compare 升序 = 越好越前），给结果池的二分插入用。</summary>
    static readonly IComparer<LoadoutResult> ResultCmp =
        Comparer<LoadoutResult>.Create(LoadoutResult.Compare);

    /// <summary>按「低槽位浪费」排名比较，给备用结果池用。</summary>
    static readonly IComparer<LoadoutResult> SlotFitCmp =
        Comparer<LoadoutResult>.Create(LoadoutResult.CompareSlotFit);

    /// <summary>求解入口。</summary>
    /// <param name="shouldStop">可选：每 16k 个节点问一次，返回 true 立刻收工（界面「停止计算」）。</param>
    /// <param name="onProgress">可选：进度回调（节点数 / 已找到 / 已用时），用于加载动画。</param>
    public static LoadoutReport Solve(IReadOnlyList<SkillGoal> goalsRaw, LoadoutOptions opt,
                                      Func<bool>? shouldStop = null,
                                      Action<LoadoutProgress>? onProgress = null)
    {
        var sw = Stopwatch.StartNew();
        var db = MhwDatabase.Current;
        using var log = LoadoutSolveLog.TryCreate(opt.DetailedLogDirectory);

        if (log != null)
        {
            log.Section("排查上下文");
            if (opt.DetailedLogContext != null)
                foreach (var kv in opt.DetailedLogContext) log.Kv(kv.Key, kv.Value);

            log.Section("请求选项");
            log.Kv("配装取向", opt.Mode);
            log.Kv("指定武器", opt.WeaponName ?? "(自动/未指定)");
            log.Kv("指定护石", opt.CharmName ?? "(自动)");
            log.Kv("只用库存珠子", opt.UseOnlyOwnedDecorations);
            log.Kv("珠子库存", $"{opt.DecorationStock.Count} 种 / {opt.DecorationStock.Values.Sum()} 颗");
            log.Kv("最大返回方案数", opt.MaxResults);
            log.Kv("每部位候选上限", opt.MaxPiecesPerPart);
            log.Kv("时间预算(ms)", opt.TimeBudgetMs == 0 ? "0（不限）" : opt.TimeBudgetMs.ToString());
            log.Kv("节点上限", opt.NodeLimit == 0 ? "0（不限）" : opt.NodeLimit.ToString());
            log.Kv("防具最高稀有度", opt.MaxArmorRarity);
            log.Kv("防具最低稀有度", opt.MinArmorRarity == 0 ? "0（自动）" : opt.MinArmorRarity.ToString());
            log.Kv("护石最高稀有度", opt.MaxCharmRarity);
            log.Kv("按存档解锁的防具白名单", opt.CraftableArmor == null ? "null（不限）" : $"{opt.CraftableArmor.Count} 件");
            log.Kv("按存档解锁的护石白名单", opt.CraftableCharms == null ? "null（不限）" : $"{opt.CraftableCharms.Count} 枚");
            log.Items("排除词条", (opt.ExcludedSkills ?? new HashSet<string>()).OrderBy(x => x, StringComparer.Ordinal));
            log.Items("排除装备", (opt.ExcludedPieces ?? new HashSet<string>()).OrderBy(x => x, StringComparer.Ordinal));
            LogNames(log, "可用防具白名单", opt.CraftableArmor);
            LogNames(log, "可用护石白名单", opt.CraftableCharms);

            log.Section("原始目标");
            log.Kv("数量", goalsRaw.Count);
            log.Items("列表", goalsRaw.Select((g, i) =>
                $"#{i} {g.Skill} Lv{g.Level} 档={g.Tier} 顺序={g.Priority}"));
        }

        // 目标技能归一：去空、同名取最高等级与最靠前的优先级、按档位+优先级排序、限量
        // 排序后：必须档全在前、然后尽量档、最后加分档；同档内按 Priority。
        var goals = goalsRaw
            .Where(g => !string.IsNullOrWhiteSpace(g.Skill) && g.Level > 0)
            .GroupBy(g => g.Skill.Trim())
            .Select(g => new SkillGoal(g.Key,
                                       Math.Clamp(g.Max(x => x.Level), 1, Mask),
                                       g.Min(x => x.Priority),
                                       (GoalTier)g.Min(x => (int)x.Tier)))
            .OrderBy(g => (int)g.Tier)
            .ThenBy(g => g.Priority)
            .ThenBy(g => g.Skill, StringComparer.Ordinal)
            .Take(MaxGoals)
            .ToList();

        if (goals.Count == 0)
        {
            log?.Section("提前结束");
            log?.Kv("原因", "归一后没有有效目标");
            return new LoadoutReport { Note = "请先选择至少一个目标技能" };
        }

        // 套装技能（系列技能）：靠穿同系列件数触发，件固有技能和珠子都不给，
        // 所以它们走另一条结算路径，不参与珠子需求计算。
        var setBonusBySlug = db.SetBonuses;
        var setBonusByName = db.SetBonusByName;

        // 技能名必须在技能表里，否则整个求解没有意义（例如把珠子名「友爱珠」当成技能）
        var known = db.Skills.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var unknown = goals.Where(g => !known.Contains(g.Skill)).Select(g => g.Skill).ToList();
        if (unknown.Count > 0)
        {
            log?.Section("提前结束");
            log?.Kv("原因", "目标技能不在技能表中");
            log?.Items("未知技能", unknown);
            string hint = string.Join("、", db.Skills
                .Where(s => unknown.Any(u => s.Name.Contains(u, StringComparison.OrdinalIgnoreCase)
                                          || u.Contains(s.Name, StringComparison.Ordinal)))
                .Take(6).Select(s => s.Name));
            return new LoadoutReport
            {
                Goals = goals,
                Note = $"技能表里没有「{string.Join("、", unknown)}」" +
                       (hint.Length > 0 ? $"；是不是想找：{hint}" : "；请从技能列表里选"),
            };
        }

        // 目标与排除撞车：同一个技能既想要又要排除，必然无解，早点退出别让搜索白跑几秒
        var clash = goals.Where(g => opt.ExcludedSkills.Contains(g.Skill) &&
                                     !setBonusByName.ContainsKey(g.Skill))
                         .Select(g => g.Skill).ToList();
        if (clash.Count > 0)
        {
            log?.Section("提前结束");
            log?.Kv("原因", "目标技能与排除词条冲突");
            log?.Items("冲突技能", clash);
            return new LoadoutReport
            {
                Goals = goals,
                Note = $"「{string.Join("、", clash)}」既在目标技能里又被排除，去掉其中一个再来",
            };
        }

        int n = goals.Count;
        var idx = new Dictionary<string, int>(StringComparer.Ordinal);
        var isSetBonus = new bool[n];
        var goalBonusSlug = new string[n];
        for (int i = 0; i < n; i++)
        {
            idx[goals[i].Skill] = i;
            if (setBonusByName.TryGetValue(goals[i].Skill, out var sb))
            {
                isSetBonus[i] = true;
                goalBonusSlug[i] = sb.Slug;
            }
        }

        // 珠子先补谁的权重：必须档 >> 尽量档 >> 加分档；同档内按顺序略降，
        // 这样「同为必须档时先补排前面的」，而跨档永不交叉（2000-160 仍远大于 1000）。
        var weight = new int[n];
        int rankMust = 0, rankWant = 0;
        for (int i = 0; i < n; i++)
        {
            weight[i] = goals[i].Tier switch
            {
                GoalTier.Must => 2000 - 10 * rankMust++,
                GoalTier.Want => 1000 - 10 * rankWant++,
                _ => 100,
            };
        }

        // 每个目标技能的游戏内上限（技能表的 maxLevel）：堆到上限以上毫无意义，
        // 不封顶的话搜索会挑一堆「看破+3」的装备堆到 Lv13，白占部位。
        // 套装技能的上限取它最高档的等级（穿满也就那么多级）。
        var caps = new int[n];
        for (int i = 0; i < n; i++)
        {
            int max;
            if (isSetBonus[i] && setBonusBySlug.TryGetValue(goalBonusSlug[i], out var bto))
                max = bto.Ranks.Count == 0 ? 1 : bto.Ranks.Max(r => r.Level);
            else
                max = db.Skills.FirstOrDefault(s => s.Name == goals[i].Skill)?.MaxLevel ?? 7;
            caps[i] = Math.Max(goals[i].Level, Math.Clamp(max, 1, Mask));
        }

        // 上限解锁（极意）：每个技能都先记下「没极意时的基础上限」和它的解锁来源；
        // 结算时不管目标有没有超过基础上限，都要按实际凑出的套装件数决定生效上限。
        // 比如精灵加护目标 Lv3，基础就是 3；没凑出金火龙真髓时装备多给的 1 级不能显示成 Lv4。
        var baseMax = new int[n];
        var capUnlocks = new List<CapUnlockDto>[n];
        for (int i = 0; i < n; i++)
        {
            baseMax[i] = caps[i];
            capUnlocks[i] = new List<CapUnlockDto>();
            if (isSetBonus[i]) continue;
            if (!db.SkillCaps.TryGetValue(goals[i].Skill, out var sc)) continue;
            baseMax[i] = Math.Min(caps[i], Math.Max(1, sc.BaseMax));
            capUnlocks[i] = sc.Unlocks;
        }

        if (log != null)
        {
            log.Section("归一后的目标（顺序=优先级，从高到低）");
            for (int i = 0; i < n; i++)
            {
                string unlockText = capUnlocks[i].Count == 0
                    ? "(无)"
                    : string.Join(" 或 ", capUnlocks[i].Select(u => $"{u.Bonus} Lv{u.Level}（需{u.Pieces}件）"));
                log.Kv($"目标#{i} {goals[i].Skill}",
                       $"Lv{goals[i].Level} 档={goals[i].Tier} 顺序={goals[i].Priority} " +
                       $"权重={weight[i]} 上限={caps[i]} 基础上限={baseMax[i]} " +
                       $"套装技能={isSetBonus[i]}{(isSetBonus[i] ? $"({goalBonusSlug[i]})" : "")} " +
                       $"上限解锁={unlockText}");
            }
        }

        // 武器：只提供槽位与防御
        WeaponDto? weapon = null;
        if (!string.IsNullOrWhiteSpace(opt.WeaponName))
            weapon = db.Weapons.FirstOrDefault(w => w.Name == opt.WeaponName.Trim());
        int[] weaponSlots = weapon?.Slots?.ToArray() ?? Array.Empty<int>();
        string weaponName = weapon?.Name ?? "（未指定武器）";
        int weaponDef = weapon?.Defense ?? 0;

        // 珠子池（只保留能补目标技能的）
        var decos = BuildDecorations(idx, n, opt);

        // 每个目标技能在珠子侧的上界：
        //   · minSlot —— 能补它的珠子最低要几级孔；
        //   · skillStock —— 库存里这颗技能总共能补多少「级」（+2 珠算 2 级，不能按珠子颗数算）；
        //   · slotGain[g][L] —— 一个 L 级孔插一颗珠最多补多少级该技能。
        //     4 级孔能插 达人珠2【4】(看破+2)、耐性珠3(耐性+3)、植学珠4【4】(植生学+4)，
        //     之前按「每孔最多补 1 级」估上界会把本来能补满的组合误剪掉。
        var minSlot = new int[n];
        var skillStock = new int[n];
        var slotGain = new int[n][];
        for (int g = 0; g < n; g++)
        {
            slotGain[g] = new int[5];
            if (isSetBonus[g]) { minSlot[g] = 0; skillStock[g] = 0; continue; }
            int ms = int.MaxValue, lv = 0;
            foreach (var d in decos)
            {
                int gain = Lv(d.G, g);
                if (gain <= 0) continue;
                ms = Math.Min(ms, d.Slot);
                lv += d.Qty * gain;
            }
            minSlot[g] = ms == int.MaxValue ? 0 : ms;
            skillStock[g] = lv;
            for (int L = 1; L <= 4; L++)
            {
                int best = 0;
                foreach (var d in decos)
                    if (d.Slot <= L) best = Math.Max(best, Lv(d.G, g));
                slotGain[g][L] = best;
            }
        }

        // 护石候选项（套装技能护石给不了，PickCharms 里自然会跳过）
        var charmPool = PickCharms(db, idx, n, opt, weight);

        if (log != null)
        {
            log.Section("武器与护石");
            log.Kv("武器解析", weapon == null
                ? (string.IsNullOrWhiteSpace(opt.WeaponName) ? "未指定武器（无槽位）" : $"「{opt.WeaponName}」未在武器库找到")
                : $"{weapon.Name} 稀有度={weapon.Rarity} 防御={weapon.Defense} 槽位=[{string.Join("-", weaponSlots)}]");
            log.Kv("护石是否锁定", !string.IsNullOrWhiteSpace(opt.CharmName) && charmPool.Count > 0);
            log.Items("护石池", charmPool.Select(c =>
                $"{c.Name} 稀有度={c.Rarity} 技能=[{SkillListText(c.Skills)}]"));

            log.Section("珠子池与各目标补给上界");
            log.Kv("参与珠子数", decos.Count);
            for (int g = 0; g < n; g++)
            {
                if (isSetBonus[g]) continue;
                log.Kv($"目标#{g} {goals[g].Skill}",
                       $"可补最低孔={minSlot[g]} 库存可补等级={skillStock[g]} " +
                       $"单孔上限(L1..L4)={string.Join("/", slotGain[g].Skip(1))}");
            }
            log.Items("可用珠子", decos
                .OrderByDescending(d => d.GainSum)
                .ThenBy(d => d.OffGoal)
                .ThenBy(d => d.Slot)
                .ThenBy(d => d.Id)
                .Select(d =>
                {
                    int owned = opt.DecorationStock.TryGetValue(d.Id, out int q) ? q : 0;
                    return $"id={d.Id} {d.Name}【{d.Slot}】 使用数量={d.Qty} 库存={owned} " +
                           $"目标贡献=[{GrantText(d.G, goals, n)}] 目标外等级={d.OffGoal} 全词条等级和={d.GrantSum}";
                }));
        }

        // 一颗珠子最多能补几级目标技能（植学珠4 那种是 4 级），回溯里按槽数估上界时用它
        int maxPerDeco = 1;
        foreach (var d in decos) maxPerDeco = Math.Max(maxPerDeco, d.GainSum);

        // 凑极意的首选方案：每个「超基础值」的目标，挑所需件数最少的解锁来源，
        // 合成「这套系列至少穿几件」。同系列多个目标只要求最多的那个。
        var capReqMap = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < n; i++)
        {
            // 只有目标本身超过基础上限时，才需要强制凑极意套装；
            // 目标在基础上限以内的技能（如加护 Lv3）不受影响。
            if (goals[i].Level <= baseMax[i] || baseMax[i] >= caps[i]) continue;
            if (capUnlocks[i].Count == 0) continue;
            var best = capUnlocks[i].OrderBy(u => u.Pieces).ThenBy(u => u.Level).First();
            if (!db.SetBonusByName.TryGetValue(best.Bonus, out var bslug) || string.IsNullOrEmpty(bslug.Slug))
                continue;
            capReqMap[bslug.Slug] = Math.Max(capReqMap.TryGetValue(bslug.Slug, out int had) ? had : 0, best.Pieces);
        }

        // 目标相关的只读参数打包，省得在搜索链上一直传一堆数组
        var gctx = new GoalCtx
        {
            Goals = goals,
            N = n,
            MinSlot = minSlot,
            SkillStock = skillStock,
            SlotGain = slotGain,
            MaxPerDeco = maxPerDeco,
            Weight = weight,
            Caps = caps,
            IsSetBonus = isSetBonus,
            GoalBonusSlug = goalBonusSlug,
            SetBonusBySlug = setBonusBySlug,
            BaseMax = baseMax,
            CapUnlocks = capUnlocks,
            UnlockAll = db.SkillCapUnlockAll,
            CapReqs = capReqMap.Select(kv => (kv.Key, kv.Value)).ToList(),
            Idx = idx,
        };

        var ctx = new SearchCtx();

        // 防具稀有度的「阶段下限」：进度到了 R{n}，就用 R{n}、R{n} 以上（票券解锁的照旧放行）
        // 和低一级 R{n-1} 的件来算；再低一档的件基本没有出场价值，留在候选里只会拖慢 DFS。
        // 这一档凑不出目标（必须档凑不齐 / 只有软目标时拿不全）才自动放宽到全部稀有度重搜一遍。
        int floorHi = opt.MinArmorRarity > 0
            ? opt.MinArmorRarity
            : (opt.MaxArmorRarity is >= 1 and < 12 ? Math.Max(1, opt.MaxArmorRarity - 1) : 1);
        if (opt.MaxArmorRarity is >= 1 and < 12 && floorHi > opt.MaxArmorRarity) floorHi = opt.MaxArmorRarity;

        if (capReqMap.Count > 0)
        {
            log?.Section("极意（上限解锁）件数前置要求");
            foreach (var kv in capReqMap)
                log?.Kv("系列 slug", $"{kv.Key} 至少 {kv.Value} 件");
        }
        else
        {
            log?.Section("极意（上限解锁）件数前置要求");
            log?.Kv("要求", "(无)");
        }

        // 两遍搜索：
        //   第 1 遍 —— 强制凑出极意（否则「挑战者 7」永远只是嘴上达成）；
        //   第 2 遍 —— 放开凑件要求，退化成「上限没解锁、如实标 Lv5」的方案。
        // 第 1 遍已经给出合格方案时就不跑第 2 遍，省时间。
        int passes = capReqMap.Count > 0 ? 2 : 1;
        int mustCount = goals.Count(g => g.Tier == GoalTier.Must);

        log?.Section("搜索阶段");
        log?.Kv("防具稀有度上限", opt.MaxArmorRarity);
        log?.Kv("防具稀有度下限(R0 首轮)", floorHi);
        log?.Kv("搜索遍数", passes);
        log?.Kv("必须档目标数", mustCount);
        log?.Kv("展开策略", "五部位防具组合枚举；自动护石最后补位，指定护石先扣等级");

        var ordered = new List<LoadoutResult>();
        var fitOrdered = new List<LoadoutResult>();
        var fitted = new List<LoadoutResult>();
        bool relaxed = false;
        bool floorRelaxed = false;

        for (int fi = 0; fi < 2; fi++)
        {
            int floor = fi == 0 ? floorHi : 1;
            if (fi == 1 && floorHi <= 1) break;
            ctx.Converged = false;
            ctx.Cancelled = false;
            ctx.TimedOut = false;

            var results = new List<LoadoutResult>();
            var fitResults = new List<LoadoutResult>();
            for (int pass = 0; pass < passes; pass++)
            {
                ctx.Converged = false;      // 每遍独立判定收敛（第一遍收敛不代表放开版也收敛）
                bool requireCap = pass == 0 && capReqMap.Count > 0;
                // 预算 0 = 不限：一路跑到穷举完或收敛（界面默认走这条，配合「停止计算」按钮）
                int passBudget = opt.TimeBudgetMs <= 0
                    ? 0
                    : (passes == 1 ? opt.TimeBudgetMs : Math.Max(400, opt.TimeBudgetMs / 2));
                int before = results.Count;
                log?.Kv($"搜索 R{floor} 第{pass + 1}遍",
                        $"强制极意={requireCap} 时间预算={(passBudget == 0 ? "不限" : passBudget + "ms")} 已有结果={before}");

                // 护石不再逐个跑一遍完整搜索：它是最后一步的补位，五件和珠子定完才知道缺什么。
                results.AddRange(Search(db, gctx, idx, weapon, weaponSlots, weaponName, weaponDef,
                                        charmPool, decos, opt, passBudget, requireCap, ctx,
                                        out var passFit, floor, pass, shouldStop, onProgress, log));
                fitResults.AddRange(passFit);

                // 用户按了停止 / 撞上时间与节点上限：别再跑第二遍
                if (ctx.Cancelled || ctx.TimedOut) break;

                // 第 1 遍就凑出了合格方案（必须档全达成）就不用再跑放开版
                if (pass == 0 && results.Skip(before).Any(r => r.MustOk)) break;
            }

            // 排序 + 按防具组合去重
            ordered = results
                .GroupBy(r => r.PieceLine + "|" + r.CharmName)
                .Select(g => g.OrderBy(x => x, Comparer<LoadoutResult>.Create(LoadoutResult.Compare)).First())
                .ToList();
            ordered.Sort(LoadoutResult.Compare);
            fitOrdered = fitResults
                .GroupBy(r => r.PieceLine + "|" + r.CharmName)
                .Select(g => g.OrderBy(x => x, SlotFitCmp).First())
                .OrderBy(x => x, SlotFitCmp)
                .ToList();

            // 「必须达成」是硬约束：达不到的整套丢掉，不然用户会看到一堆必须档缺口的方案。
            // 一套都达不到时才放宽（否则界面全空、更没法用），并在提示里说清楚。
            relaxed = false;
            fitted = fitOrdered.Where(r => r.MustOk).ToList();
            if (mustCount > 0)
            {
                var qualified = ordered.Where(r => r.MustOk).ToList();
                if (qualified.Count > 0)
                {
                    ordered = qualified;
                    // 备用池没攒到时，从合规池里补挑一套槽位最贴合的，保证备选不缺席
                    if (fitted.Count == 0)
                        fitted = qualified.OrderBy(x => x, SlotFitCmp).Take(40).ToList();
                }
                else relaxed = ordered.Count > 0;
            }

            // 这一档算「够用」吗？有必须档看有没有全达成的方案；只有软目标看尽量档能不能全部拿下。
            // 够用就停在当前稀有度下限，不放宽到更低稀有度的件。
            bool satisfied = floor <= 1 || ctx.Cancelled || ctx.TimedOut
                || (mustCount > 0 ? ordered.Any(r => r.MustOk) : ordered.Any(r => r.UnmetSkills == 0));
            log?.Kv($"稀有度下限 R{floor} 汇总",
                    $"原始结果={results.Count} 去重后={ordered.Count} 收敛={ctx.Converged} " +
                    $"超时={ctx.TimedOut} 取消={ctx.Cancelled} 必须放宽={relaxed} 放宽到全稀有度={!satisfied}");
            if (satisfied) break;
            floorRelaxed = true;
        }

        // 多样性筛选：优先给出走了不同部位配装的方案，
        // 避免满屏都是「只换一条腿」的近似重复。
        int want = Math.Max(1, opt.MaxResults);
        var top = new List<LoadoutResult>();
        foreach (var r in ordered)
        {
            if (top.Count >= want) break;
            if (top.Any(t => SharedPieces(t, r) >= 4)) continue;
            top.Add(r);
        }
        // 够不够都补满（差异方案不足时，允许近似重复）
        if (top.Count < want)
        {
            foreach (var r in ordered)
            {
                if (top.Count >= want) break;
                if (top.Contains(r)) continue;
                top.Add(r);
            }
        }

        // 同档位取舍备选：严格按目标顺序排出的主方案照旧保留，
        // 另外保证列表里有一套槽位最贴合（高槽不插低珠）的方案。
        // 两套并存，用户能同时看到「先满足目标顺序」和「少浪费孔位」的做法。
        if (!relaxed && want >= 3 && fitted.Count > 0)
        {
            var alt = fitted[0];
            var existing = top.FirstOrDefault(t => t.SlotWaste <= alt.SlotWaste);
            if (existing != null)
            {
                existing.AltTag = "低槽位浪费";
                int at = top.IndexOf(existing);
                if (at > 2)
                {
                    top.RemoveAt(at);
                    top.Insert(2, existing);
                }
            }
            else
            {
                top.RemoveAll(t => t.PieceLine == alt.PieceLine && t.CharmName == alt.CharmName);
                if (top.Count >= want) top.RemoveAt(top.Count - 1);
                alt.AltTag = "低槽位浪费";
                top.Insert(Math.Min(2, top.Count), alt);
            }
        }

        string decoScope = opt.UseOnlyOwnedDecorations ? "当前库存珠子" : "珠子不限";
        string note;
        if (top.Count == 0)
            note = "没有找到可行组合：试着减少目标技能、放宽等级，或换成不限库存";
        else if (relaxed)
        {
            // 放宽时把「为什么凑不出来」写清楚：套装技能目标最常见的原因是
            // 可用防具范围里同系列件数根本不够（例如还没打过冰呪龙）
            var hints = new List<string>();
            for (int i = 0; i < goals.Count; i++)
            {
                if (!isSetBonus[i]) continue;
                if (!setBonusBySlug.TryGetValue(goalBonusSlug[i], out var bto)) continue;
                int needPieces = 0;
                foreach (var r in bto.Ranks)
                    if (r.Level >= goals[i].Level && (needPieces == 0 || r.Pieces < needPieces))
                        needPieces = r.Pieces;
                if (needPieces <= 0) continue;
                int avail = opt.CraftableArmor == null
                    ? db.AllArmorPieces.Count(p => p.BonusSlug == goalBonusSlug[i])
                    : db.AllArmorPieces.Count(p => p.BonusSlug == goalBonusSlug[i] && opt.CraftableArmor.Contains(p.Name));
                if (avail >= needPieces) continue;
                // 结果提示是单行（放不下就省略号），所以只说最关键的数字：可用几件 / 需要几件
                hints.Add($"「{goals[i].Skill}」可用 {avail}/{needPieces} 件");
            }
            note = hints.Count > 0
                ? "必须未达成：" + string.Join("；", hints)
                : $"没有组合能满足 {mustCount} 项「必须达成」，下面是尽量接近的方案";
        }
        else
            note = (floorRelaxed ? $"R{floorHi} 以上凑不出，已放宽到全部稀有度；" : "")
                 + "在" + decoScope + "的条件下搜索";

        if (log != null)
        {
            log.Section("求解结果摘要");
            log.Kv("总耗时(ms)", sw.ElapsedMilliseconds);
            log.Kv("探索节点", ctx.Nodes);
            log.Kv("超时", ctx.TimedOut);
            log.Kv("取消", ctx.Cancelled);
            log.Kv("收敛(非穷举)", ctx.Converged);
            log.Kv("放宽到全部稀有度", floorRelaxed);
            log.Kv("必须档放宽", relaxed);
            log.Kv("去重后方案数(放宽筛选前)", ordered.Count);
            log.Kv("最终返回方案数", top.Count);
            log.Kv("提示", note);
            for (int i = 0; i < top.Count; i++)
                LogResult(log, i + 1, top[i]);
        }

        return new LoadoutReport
        {
            Goals = goals,
            Results = top,
            ElapsedMs = (int)sw.ElapsedMilliseconds,
            ExploredNodes = ctx.Nodes,
            TimedOut = ctx.TimedOut,
            Cancelled = ctx.Cancelled,
            Converged = ctx.Converged,
            Exhausted = !ctx.TimedOut && !ctx.Cancelled && !ctx.Converged,
            Note = note,
        };
    }

    // ═══════════════ 珠子池 ═══════════════

    /// <summary>两套方案共用了几个部位（按件名比对）。</summary>
    static int SharedPieces(LoadoutResult a, LoadoutResult b)
    {
        int c = 0;
        foreach (var p in a.Pieces)
            if (b.Pieces.Any(q => q.Part == p.Part && q.Name == p.Name)) c++;
        return c;
    }

    sealed class DecoOpt
    {
        public int Id;
        public string Name = "";
        public int Slot;
        public int Qty;
        public long G;          // 目标技能贡献（打包）
        public int GainSum;     // 目标技能等级和，用于排序
        /// <summary>珠子全部词条的等级和（含目标外词条）。</summary>
        public int GrantSum;
        /// <summary>目标外词条的等级和 —— 插进去就是纯浪费的等级。</summary>
        public int OffGoal;
        /// <summary>这颗珠子能补哪几项目标技能（位掩码，第 g 位 = 有贡献）。
        /// 回填珠子时要对每颗珠子判「跟当前缺口有没有交集」，位运算比逐项查等级快得多，
        /// 而这段是每个方案都要跑上几千次的内循环。</summary>
        public uint Mask;
    }

    static List<DecoOpt> BuildDecorations(Dictionary<string, int> idx, int n, LoadoutOptions opt)
    {
        var list = new List<DecoOpt>(256);
        foreach (var d in DecorationCatalog.All)
        {
            // 排除词条：珠子只要带被排除的技能就不能用
            if (opt.ExcludedSkills.Count > 0 && d.Skills.Any(s => opt.ExcludedSkills.Contains(s.Name))) continue;

            long g = PackGrants(d.Skills, idx);
            if (g == 0) continue;                       // 与目标技能无关的珠子不参与

            int qty = opt.UseOnlyOwnedDecorations
                ? opt.DecorationStock.TryGetValue(d.Id, out int q) ? q : 0
                : 99;
            if (qty <= 0) continue;

            int gain = 0;
            uint mask = 0;
            for (int i = 0; i < n; i++)
            {
                int lv = Lv(g, i);
                gain += lv;
                if (lv > 0) mask |= 1u << i;
            }

            // 全部词条等级（含目标外的）：与 gain 的差就是「插了也用不上」的等级。
            // 之前只看目标词条，双词条珠里那半根浪费完全不可见，于是
            // 「超心·整备」和「超心·加护」在加护已满足时被判成同分，靠名字顺序乱选。
            int grantSum = 0;
            foreach (var s in d.Skills) grantSum += s.Level;

            list.Add(new DecoOpt
            {
                Id = d.Id,
                Name = d.NameCn,
                Slot = d.Slot <= 0 ? 1 : d.Slot,
                Qty = qty,
                G = g,
                GainSum = gain,
                GrantSum = grantSum,
                OffGoal = Math.Max(0, grantSum - gain),
                Mask = mask,
            });
        }

        // 槽位需求低的先试：低等级珠优先落到小槽，别一开始就占着高槽
        list.Sort((a, b) =>
        {
            int c = a.Slot.CompareTo(b.Slot);
            if (c != 0) return c;
            c = b.GainSum.CompareTo(a.GainSum);
            if (c != 0) return c;
            return string.CompareOrdinal(a.Name, b.Name);
        });
        return list;
    }

    static long PackSkills(IReadOnlyList<ArmorSkillDto> skills, Dictionary<string, int> idx)
    {
        long p = 0;
        foreach (var s in skills)
            if (idx.TryGetValue(s.Name, out int g))
                p += Step(g, Math.Min(s.Level, Mask));
        return p;
    }

    static long PackGrants(IReadOnlyList<DecorationCatalog.SkillGrant> skills, Dictionary<string, int> idx)
    {
        long p = 0;
        foreach (var s in skills)
            if (idx.TryGetValue(s.Name, out int g))
                p += Step(g, Math.Min(s.Level, Mask));
        return p;
    }

    // ═══════════════ 护石候选 ═══════════════

    static List<CharmDto> PickCharms(MhwDatabase db, Dictionary<string, int> idx, int n, LoadoutOptions opt,
                                     int[] weight)
    {
        if (!string.IsNullOrWhiteSpace(opt.CharmName))
        {
            var one = db.Charms.FirstOrDefault(c => c.Name == opt.CharmName!.Trim());
            if (one != null && opt.ExcludedSkills.Count > 0 &&
                one.Skills.Any(s => opt.ExcludedSkills.Contains(s.Name)))
            {
                // 指定的护石带被排除的词条：当作没有可用护石
                return new List<CharmDto> { new() { Name = "—" } };
            }
            if (one != null && opt.ExcludedPieces != null && opt.ExcludedPieces.Contains(one.Name))
            {
                // 指定的护石被手动排除：同样当作没有可用护石
                return new List<CharmDto> { new() { Name = "—" } };
            }
            return one == null ? new List<CharmDto> { new() { Name = "—" } } : new List<CharmDto> { one };
        }

        // 自动：按「覆盖目标技能的等级和」降序，取前 10 个不同技能组合的护石。
        // 按档位/优先级加权：必须档的护石要排在最前面，不能因为一颗护石凑了两个添头就把必须档的挤出去。
        // 护石没有加工屋位图，只能用进度估出来的稀有度上限（MR/HR）来卡，
        // 不能再按「素材里带票」放宽 —— 冰呪龙票、冰牙龙票、溟波龙票这类 R12 护石
        // 还要大灵脉玉/冥晶原石，主线没推到就是做不出来，放宽会把越级护石推给还没通关的人。
        var scored = db.Charms
            .Where(c => opt.MaxCharmRarity >= 12 || opt.MaxCharmRarity <= 0 || c.Rarity <= opt.MaxCharmRarity)
            .Where(c => opt.CraftableCharms == null || opt.CraftableCharms.Contains(c.Name))
            .Where(c => opt.ExcludedPieces == null || !opt.ExcludedPieces.Contains(c.Name))
            .Where(c => opt.ExcludedSkills.Count == 0 || !c.Skills.Any(s => opt.ExcludedSkills.Contains(s.Name)))
            .Select(c => new
            {
                Charm = c,
                Pack = PackSkills(c.Skills, idx),
                Sum = c.Skills.Where(s => idx.ContainsKey(s.Name)).Sum(s => s.Level * weight[idx[s.Name]]),
            })
            .Where(x => x.Sum > 0)
            .OrderByDescending(x => x.Sum)
            .ThenByDescending(x => x.Charm.Rarity)
            .ToList();

        if (scored.Count == 0)
            return new List<CharmDto> { new() { Name = "—" } };   // 没有相关护石，留个空位

        var picked = new List<CharmDto>();
        var seen = new HashSet<long>();
        foreach (var x in scored)
        {
            if (!seen.Add(x.Pack)) continue;
            picked.Add(x.Charm);
            if (picked.Count >= 10) break;
        }
        return picked;
    }

    // ═══════════════ 防具候选 ═══════════════

    sealed class Cand
    {
        public string Name = "";
        public string Part = "";
        public string PartCn = "";
        public string SetName = "";
        public string BonusName = "";
        public int Defense;
        public int[] Slots = Array.Empty<int>();
        public long G;
        public int BonusIdx = -1;
        /// <summary>true = 这件属于某个「目标套装技能」的系列，排序要往前顶。</summary>
        public bool IsGoalBonus;
        /// <summary>这件自带、但目标里没有的技能等级之和（穿上了纯属搭头，珠子优先时要压一压）。</summary>
        public int Waste;
        /// <summary>按目标档位加权后的「有效技能和」：必须档 ×3、尽量档 ×1、添头 ×0。</summary>
        public int Weighted;
        public string SlotText = "—";
        public string SkillText = "—";
    }

    /// <summary>
    /// 同一部位的候选里，把所有评分口径上的等价件合并成一件。
    /// 等价 = 目标技能等级向量（G）+ 孔位（Slots）+ 套装索引（BonusIdx）+ 白带词条（Waste）+ 防御 全相等，
    /// 这种两件在 LoadoutResult.Compare 的每一级上都打平，唯一的差别是名字。
    /// 合并只影响「展示哪件」，不会漏掉更优解 —— 但能把 46⁵ 砍下很大一截。
    /// </summary>
    static List<Cand>[] DedupCandidates(List<Cand>[] cands)
    {
        var result = new List<Cand>[cands.Length];
        for (int pi = 0; pi < cands.Length; pi++)
        {
            var keep = new Dictionary<(long G, string Slots, int Bonus, int Waste, int Def), Cand>();
            foreach (var c in cands[pi])
            {
                var key = (c.G, string.Join(",", c.Slots), c.BonusIdx, c.Waste, c.Defense);
                if (keep.TryAdd(key, c)) continue;

                // 同分同装的另一件：留套装名更靠前的那件没用，留「名字更短」的更稳，
                // 只是为了让「弧锁 α」这种和「弧锁 β」打平时展示固定下来。
                var old = keep[key];
                if (string.CompareOrdinal(c.Name, old.Name) < 0) keep[key] = c;
            }
            result[pi] = keep.Values.ToList();
        }
        return result;
    }

    /// <summary>
    /// 同部位候选的支配剪枝：件 A 的每一项都不比 B 差（目标技能等级、孔位、白带词条、防御，且同套装），
    /// 那么任何用到 B 的方案把 B 换成 A 都不会更差，B 可以从候选里删掉。
    /// 46 件里一堆「技能少一档、孔位还小」的件会这样被挤出去 ——
    /// 这是取消时间预算以后压住 46⁵ 的第二道闸（第一道是必须档上界剪枝）。
    /// 珠子优先时不比孔位（那个模式孔多反而可能空着，Compare 里空孔越少越好），要求孔位完全一致。
    /// </summary>
    static List<Cand>[] PruneCandidates(List<Cand>[] cands, LoadoutMode mode, int n)
    {
        var result = new List<Cand>[cands.Length];
        for (int pi = 0; pi < cands.Length; pi++)
        {
            var list = cands[pi];
            var alive = new bool[list.Count];
            Array.Fill(alive, true);
            for (int i = 0; i < list.Count; i++)
            {
                if (!alive[i]) continue;
                for (int j = i + 1; j < list.Count; j++)
                {
                    if (!alive[j]) continue;
                    if (Dominates(list[i], list[j], mode, n)) alive[j] = false;
                    else if (Dominates(list[j], list[i], mode, n)) { alive[i] = false; break; }
                }
            }
            var keep = new List<Cand>(list.Count);
            for (int i = 0; i < list.Count; i++) if (alive[i]) keep.Add(list[i]);
            result[pi] = keep;
        }
        return result;
    }

    /// <summary>a 是否在评分口径上处处不弱于 b（且至少一处更强）。</summary>
    static bool Dominates(Cand a, Cand b, LoadoutMode mode, int n)
    {
        if (a.BonusIdx != b.BonusIdx) return false;      // 换套装会改变套装件数，不能替换
        if (a.IsGoalBonus != b.IsGoalBonus) return false;
        if (a.Waste > b.Waste) return false;             // 白带词条越少越好
        if (a.Defense < b.Defense) return false;         // 防御越高越好
        bool strict = a.Waste < b.Waste || a.Defense > b.Defense;

        for (int g = 0; g < n; g++)
        {
            int va = Lv(a.G, g), vb = Lv(b.G, g);
            if (va < vb) return false;
            if (va > vb) strict = true;
        }

        if (mode == LoadoutMode.DecoFirst)
        {
            if (a.Slots.Length != b.Slots.Length) return false;
            for (int i = 0; i < a.Slots.Length; i++)
                if (a.Slots[i] != b.Slots[i]) return false;
        }
        else
        {
            if (a.Slots.Length < b.Slots.Length) return false;
            for (int i = 0; i < a.Slots.Length; i++)
            {
                int sb = i < b.Slots.Length ? b.Slots[i] : 0;   // 孔位已按降序排
                if (a.Slots[i] < sb) return false;
                if (a.Slots[i] > sb) strict = true;
            }
        }
        return strict;
    }

    static List<Cand>[] BuildCandidates(MhwDatabase db, Dictionary<string, int> idx, int n,
                                        int maxPerPart, int maxRarity, int minRarity,
                                        List<string> bonusOrder, Dictionary<string, int> bonusIdxOf,
                                        HashSet<string> goalBonusSlugs, LoadoutMode mode,
                                        int[]? slotNeed, int slotQuota, int[] effGoal,
                                        int[] tierWeight,
                                        IReadOnlySet<string> excluded,
                                        IReadOnlySet<string>? craftable,
                                        IReadOnlySet<string>? excludedPieces)
    {
        var result = new List<Cand>[Parts.Length];

        for (int pi = 0; pi < Parts.Length; pi++)
        {
            var raw = new List<Cand>();
            foreach (var p in db.AllArmorPieces)
            {
                if (!string.Equals(p.Part, Parts[pi], StringComparison.OrdinalIgnoreCase)) continue;

                // 稀有度上限 = 「当前解锁进度」的近似：超出的一律不进候选；
                // 但活动票券装备不受进度约束，票够了就能做，照常放进来
                if (maxRarity > 0 && maxRarity < 12 && p.Rarity > maxRarity &&
                    !ActivityTickets.UnlocksRegardlessOfRarity(p.Materials)) continue;

                // 稀有度下限 = 「当前进度阶段」：进度到了 R{n}，再低一档（n-1）以下的件基本没有出场价值，
                // 留在池子里只会把候选撑大、拖慢 DFS。只在目标硬要求低阶件时才会被外面放宽到 1 重搜。
                if (minRarity > 1 && p.Rarity < minRarity) continue;

                // 手动排除的件（票券装备暂时做不出来之类）
                if (excludedPieces != null && excludedPieces.Contains(p.Name)) continue;

                // 「按存档解锁」：加工屋位图里没解锁的件不进候选（白名单由存档位图算出来）
                if (craftable != null && !craftable.Contains(p.Name)) continue;

                // 排除词条：件自带该技能就整件否决；套装技能被排除时，触发它的系列件也一并排除
                if (excluded.Count > 0)
                {
                    if (p.Skills.Any(s => excluded.Contains(s.Name))) continue;
                    if (!string.IsNullOrEmpty(p.BonusName) && excluded.Contains(p.BonusName)) continue;
                }

                long g = PackSkills(p.Skills, idx);
                // 既不给目标技能又没槽，必然无用 —— 但目标套装 / 极意的「凑件数」件要留下：
                // 它们哪怕零技能零槽，穿上也是在给件数做贡献。
                if (g == 0 && p.Slots.Count == 0 &&
                    (string.IsNullOrEmpty(p.BonusSlug) || !goalBonusSlugs.Contains(p.BonusSlug))) continue;

                int bi = -1;
                bool isGoalBonus = false;
                if (!string.IsNullOrEmpty(p.BonusSlug))
                {
                    if (!bonusIdxOf.TryGetValue(p.BonusSlug, out bi))
                    {
                        bi = bonusOrder.Count;
                        bonusIdxOf[p.BonusSlug] = bi;
                        bonusOrder.Add(p.BonusSlug);
                    }
                    isGoalBonus = goalBonusSlugs.Contains(p.BonusSlug);
                }

                int effSum = 0;
                int wsum = 0;
                for (int gi = 0; gi < n; gi++)
                {
                    int v = Math.Min(Lv(g, gi), effGoal[gi]);
                    effSum += v;
                    if (v > 0) wsum += v * tierWeight[gi];
                }

                raw.Add(new Cand
                {
                    Name = p.Name,
                    Part = p.Part,
                    PartCn = p.PartCn,
                    SetName = p.SetName,
                    BonusName = p.BonusName,
                    Defense = p.DefenseMax > 0 ? p.DefenseMax : p.Defense,
                    Slots = p.Slots.OrderByDescending(s => s).ToArray(),
                    G = g,
                    // 「搭头」= 自带技能里对目标没用的部分：目标里没有它，或者它的等级
                    // 已经被护石 / 目标本身吃满了（指定护石时装备不必再补那几级）。
                    Waste = Math.Max(0, p.Skills.Sum(s => s.Level) - effSum),
                    Weighted = wsum,
                    BonusIdx = bi,
                    IsGoalBonus = isGoalBonus,
                    SlotText = p.SlotText,
                    SkillText = p.SkillText,
                });
            }

            // 同「技能向量 + 槽位向量 + 套装 + 白带词条」的件只留防御最高的那件
            // （套装也进 key，否则会把「同技能同槽但属于不同套装」的件合并掉，套装技能就丢了；
            // 白带词条也进 key，同一套词条里留「更干净」的那件 —— 珠子优先时它影响排名）
            var dedup = raw
                .GroupBy(c => c.G + "|" + string.Join(",", c.Slots) + "|" + c.BonusIdx + "|" + c.Waste)
                .Select(g => g.OrderByDescending(c => c.Defense).First())
                .ToList();

            // 排序：命中目标套装技能的件最优先（否则按技能贡献排，套装件会被挤到 46 名以外，
            // 目标就永远凑不够件数）。
            // 之后的次序看取向：
            //   装备优先 —— 先看这件自带多少目标技能（技能靠衣服凑）；
            //   珠子优先 —— 用「孔值 + 目标技能等级」一个总分排（技能靠珠子凑，但白送的词条不该浪费）。
            //     孔值按可插珠的折算价值算：4 级孔能插双词条珠顶 2 级，3/2/1 级孔只能顶 1 级，
            //     所以 4 级孔记 2 分、其余记 1 分。若直接按等级求和，4-4-4 会把
            //     「孔少一级但白送两个目标等级」的件永远压死，词条就白扔了。
            dedup.Sort((a, b) =>
            {
                if (a.IsGoalBonus != b.IsGoalBonus) return a.IsGoalBonus ? -1 : 1;

                int la = a.Slots.Sum(), lb = b.Slots.Sum();
                // 「有效技能和」：超出目标、或已被护石吃掉的那部分等级不算贡献
                int sa = 0, sb = 0;
                for (int gi = 0; gi < n; gi++)
                {
                    sa += Math.Min(Lv(a.G, gi), effGoal[gi]);
                    sb += Math.Min(Lv(b.G, gi), effGoal[gi]);
                }

                if (mode == LoadoutMode.DecoFirst)
                {
                    // 珠子优先的座次按「先珠子、后装备」来定：
                    // ① 这件的孔能不能插上刚规划好的那几颗珠（Cover，主导）
                    //    但单件 cover 要按「每件该承担的珠数配额」截断 —— 五件都挑 4-4-4
                    //    的话，每件都能「装下 3 颗」，结果全队 15 个孔只插 4 颗，空一片。
                    // ② 超出配额的孔要扣分（多余的空孔纯浪费）
                    // ③ 白送的目标技能等级（白拿不亏）
                    // ④ 纯搭头词条要扣分（占着候选名额却没贡献）
                    int qa = slotQuota > 0 ? slotQuota : 99;
                    int ca = slotNeed == null ? SlotValue(a.Slots) : Math.Min(CoverOf(a.Slots, slotNeed), qa);
                    int cb = slotNeed == null ? SlotValue(b.Slots) : Math.Min(CoverOf(b.Slots, slotNeed), qa);
                    int oa = slotNeed == null ? 0 : Math.Max(0, a.Slots.Length - ca);
                    int ob = slotNeed == null ? 0 : Math.Max(0, b.Slots.Length - cb);
                    int va = 60 * ca - 12 * oa + 6 * sa - a.Waste;
                    int vb = 60 * cb - 12 * ob + 6 * sb - b.Waste;
                    if (va != vb) return vb.CompareTo(va);
                    // 总分打平时，孔更硬的优先（珠子优先下孔比词条可靠）
                    if (la != lb) return lb.CompareTo(la);
                }
                else
                {
                    // 装备优先：按档位加权后的有效技能和排（必须档 ×3、尽量档 ×1、添头 ×0）。
                    // 不能所有目标一视同仁 —— 那样「尽量档」的高等级件会把「必须档」的件挤出候选。
                    if (a.Weighted != b.Weighted) return b.Weighted.CompareTo(a.Weighted);
                    if (sa != sb) return sb.CompareTo(sa);
                    if (la != lb) return lb.CompareTo(la);
                }
                return b.Defense.CompareTo(a.Defense);
            });

            // 截断到前 N 名时再给「每项目标技能」留保底名额：
            // 大池子（按存档解锁约千件）里排序分受目标档位影响，光靠总分排序，
            // 「必须档」唯一能凑出来的那几件会被总体分更高的件挤到 46 名以外，
            // 搜索就再也无解（表现为多一条「尽量」目标就全线「必须未达成」）。
            // 保底件排在前面，DFS 也先从它们开始试。
            int max = Math.Max(6, maxPerPart);
            var keep = new List<Cand>(max);
            var keepSet = new HashSet<Cand>();
            // 目标套装 / 极意系列的件最先占位：它们是「凑件数」的硬前置，
            // 不能被保底名额或截断挤出去（否则件数永远凑不齐）。
            foreach (var c in dedup)
            {
                if (keep.Count >= max) break;
                if (c.IsGoalBonus && keepSet.Add(c)) keep.Add(c);
            }
            for (int g = 0; g < n; g++)
            {
                int k = tierWeight[g] >= 3 ? 4 : (tierWeight[g] >= 1 ? 2 : 1);
                var topOfSkill = dedup
                    .Where(c => Lv(c.G, g) > 0)
                    .OrderByDescending(c => Lv(c.G, g))
                    .ThenByDescending(c => c.Weighted)
                    .ThenByDescending(c => c.Slots.Sum())
                    .Take(k);
                foreach (var c in topOfSkill)
                    if (keep.Count < max && keepSet.Add(c)) keep.Add(c);
            }
            foreach (var c in dedup)
            {
                if (keep.Count >= max) break;
                if (keepSet.Add(c)) keep.Add(c);
            }

            result[pi] = keep;
        }

        return result;
    }

    static int SkillSum(long pack, int n)
    {
        int s = 0;
        for (int i = 0; i < n; i++) s += Lv(pack, i);
        return s;
    }

    /// <summary>
    /// 孔位的「可插珠价值」：4 级孔能插双词条珠、顶 2 级目标技能，记 2 分；
    /// 3/2/1 级孔只能插 1 级珠，各记 1 分。没有珠子规划时用它兜底。
    /// </summary>
    static int SlotValue(IReadOnlyList<int> slots)
    {
        int v = 0;
        for (int i = 0; i < slots.Count; i++) v += slots[i] >= 4 ? 2 : 1;
        return v;
    }

    /// <summary>
    /// 珠子优先的第一步：**先挑珠子，不看装备**。
    /// 从库存里按「补缺口（按目标优先级加权）多 → 目标外词条少 → 槽级小」逐颗挑，
    /// 直到目标缺口补满或库存挑空。这一步只回答「哪几颗珠、什么等级」，
    /// 孔位够不够是下一步的事 —— 顺序必须是先珠子后装备，反过来就变成拿孔位猜珠子了。
    /// </summary>
    static List<DecoOpt> PlanDecos(int[] needIn, List<DecoOpt> decos, int n, int[] weight)
    {
        var remaining = (int[])needIn.Clone();
        var qty = new int[decos.Count];
        for (int i = 0; i < decos.Count; i++) qty[i] = decos[i].Qty;

        var picked = new List<DecoOpt>();
        for (int guard = 0; guard < 64 && !AllNeededMet(remaining, n); guard++)
        {
            int best = -1, bestScore = int.MinValue, bestOff = int.MaxValue, bestSlot = 99;
            for (int i = 0; i < decos.Count; i++)
            {
                if (qty[i] <= 0) continue;
                var d = decos[i];

                int cover = 0, hits = 0;
                for (int g = 0; g < n; g++)
                {
                    int dg = Lv(d.G, g);
                    if (dg <= 0) continue;
                    int use = Math.Min(remaining[g], dg);
                    if (use > 0) { cover += use * weight[g]; hits++; }
                }
                if (cover == 0) continue;
                // 一颗同时命中两项目标的珠子，省一个孔位，按多命中给它加分
                int score = cover + (hits >= 2 ? MultiHitBonus * (hits - 1) : 0);

                bool better = best < 0
                    || score > bestScore
                    || (score == bestScore && d.OffGoal < bestOff)
                    || (score == bestScore && d.OffGoal == bestOff && d.Slot < bestSlot)
                    || (score == bestScore && d.OffGoal == bestOff && d.Slot == bestSlot
                        && string.CompareOrdinal(d.Name, decos[best].Name) < 0);
                if (!better) continue;
                best = i; bestScore = score; bestOff = d.OffGoal; bestSlot = d.Slot;
            }

            if (best < 0) break;
            var bd = decos[best];
            for (int g = 0; g < n; g++)
            {
                int gain = Lv(bd.G, g);
                if (gain > 0) remaining[g] -= Math.Min(remaining[g], gain);
            }
            qty[best]--;
            picked.Add(bd);
        }
        return picked;
    }

    /// <summary>
    /// 第二步：这件的孔位能承载规划出的几颗珠。
    /// 槽与珠都从高到低配，配上一颗算一分 —— 就是「为了插这些珠，这件衣服有用吗」。
    /// </summary>
    static int CoverOf(int[] slotsDesc, int[] slotNeed)
    {
        int n4 = slotNeed[4], n3 = slotNeed[3], n2 = slotNeed[2], n1 = slotNeed[1];
        int cover = 0;
        foreach (int s in slotsDesc)
        {
            if (s >= 4 && n4 > 0) { n4--; cover++; }
            else if (s >= 3 && n3 > 0) { n3--; cover++; }
            else if (s >= 2 && n2 > 0) { n2--; cover++; }
            else if (s >= 1 && n1 > 0) { n1--; cover++; }
        }
        return cover;
    }

    // ═══════════════ 搜索 ═══════════════

    sealed class SearchCtx
    {
        public int Nodes;
        public bool TimedOut;
        public bool Cancelled;
        /// <summary>true = 早就收敛了（连续很长一段没找到更好的方案），主动收工 —— 结果与穷举等价使用。</summary>
        public bool Converged;
        /// <summary>
        /// 「填珠 + 挑护石」的结果缓存：键 = (五件封顶后的技能向量, 各等级孔的数量编码)。
        /// 整套搜索里只有这么几万种取值，跨分支共享（只读快照，写入带上限）。
        /// </summary>
        public System.Collections.Concurrent.ConcurrentDictionary<(long Pack, int Cover), GearPlan> PlanCache = new();
    }

    /// <summary>目标相关的只读参数：优先级顺序已在 Goals 里排好，索引 0 = 最优先。</summary>
    sealed class GoalCtx
    {
        public List<SkillGoal> Goals = new();
        public int N;
        public int[] MinSlot = Array.Empty<int>();
        public int[] SkillStock = Array.Empty<int>();
        /// <summary>
        /// 每个目标技能「一颗珠子最多补几级」：SlotGain[g][L] = 占一个 L 级孔时最多补的该技能等级。
        /// 4 级孔能插 +2/+3/+4 珠，所以上界必须按这个算，不能按「每孔 1 级」。
        /// </summary>
        public int[][] SlotGain = Array.Empty<int[]>();
        /// <summary>一颗珠子最多能补的目标技能等级和（回溯里按槽数估上界用）。</summary>
        public int MaxPerDeco = 1;
        /// <summary>按优先级递减的权重，只影响「同一颗珠子先补哪个技能」。</summary>
        public int[] Weight = Array.Empty<int>();
        /// <summary>每个目标技能的游戏内上限，累计等级超过它的部分无效。</summary>
        public int[] Caps = Array.Empty<int>();
        /// <summary>该目标是不是套装技能（不靠件固有技能与珠子，靠同系列件数）。</summary>
        public bool[] IsSetBonus = Array.Empty<bool>();
        /// <summary>套装技能目标对应的 bonus slug。</summary>
        public string[] GoalBonusSlug = Array.Empty<string>();
        public IReadOnlyDictionary<string, SetBonusDto> SetBonusBySlug
            = new Dictionary<string, SetBonusDto>();

        /// <summary>
        /// 没有极意时的上限（≤ Caps）。目标超过它、方案又没凑出对应套装技能时，
        /// 只能按这个值结算 —— 游戏里等级上限没解锁，多堆的等级不生效。
        /// </summary>
        public int[] BaseMax = Array.Empty<int>();

        /// <summary>每个目标的上限解锁来源；空数组 = 该技能没有极意，或目标没超过基础值。</summary>
        public List<CapUnlockDto>[] CapUnlocks = Array.Empty<List<CapUnlockDto>>();

        /// <summary>无条件解放全部技能上限的套装技能（黑龙的传说）。</summary>
        public IReadOnlyList<CapUnlockDto> UnlockAll = Array.Empty<CapUnlockDto>();

        /// <summary>
        /// 为了凑极意要凑的套装件数（bonus slug → 件数）。
        /// 记着「这只是首选方案」：第一遍搜索按它强制凑件，凑不出来再放开跑第二遍。
        /// </summary>
        public List<(string Slug, int Need)> CapReqs = new();

        /// <summary>
        /// 护石位上界：护石池里「最能补目标」的那一颗能给的等级。
        /// 护石最后才定，这里只用来回答两个问题：珠子该预留多少、搜索上界还剩多少。
        /// </summary>
        public int[] CharmGuide = Array.Empty<int>();

        /// <summary>
        /// 判定「这套防具即使配上任意一颗护石，该技能最多能到几级」时用的护石上界：
        /// 指定护石 = 那颗护石的真实等级；自动 = 护石池里每个技能各自能给出的最高等级（逐项取 max，
        /// 不要求同时来自同一颗）。它只用于剪枝上界，不能低估 —— 低估就会把能达成的组合误剪。
        /// </summary>
        public int[] CharmBound = Array.Empty<int>();

        /// <summary>技能名 → 目标索引（挑护石时要把护石的技能打包成向量）。</summary>
        public Dictionary<string, int> Idx = new(StringComparer.Ordinal);
    }

    /// <summary>两个打包技能向量相加，逐技能封顶到 caps。</summary>
    static long AddCapped(long a, long b, int[] caps, int n)
    {
        long r = 0;
        for (int g = 0; g < n; g++)
        {
            int v = Lv(a, g) + Lv(b, g);
            if (v > caps[g]) v = caps[g];
            r += Step(g, v);
        }
        return r;
    }


    static List<LoadoutResult> Search(
        MhwDatabase db, GoalCtx gctx, Dictionary<string, int> idx,
        WeaponDto? weapon, int[] weaponSlots, string weaponName, int weaponDef,
        List<CharmDto> charmPool, List<DecoOpt> decos, LoadoutOptions opt,
        int budgetMs, bool requireCap, SearchCtx ctx, out List<LoadoutResult> fitOut,
        int minRarity = 1,
        int pass = 0, Func<bool>? shouldStop = null, Action<LoadoutProgress>? onProgress = null,
        LoadoutSolveLog? log = null)
    {
        int n = gctx.N;
        var goals = gctx.Goals;
        var sw = Stopwatch.StartNew();
        var outList = new List<LoadoutResult>();
        var outLoose = new List<LoadoutResult>();   // 必须档没达成的组合，只在没有合格方案时才拿来展示
        var fitList = new List<LoadoutResult>();    // 按槽位最贴合排的备选池，主列表外单独保留
        fitOut = fitList;

        // 护石的两种口径：
        //   ① 指定了护石 —— 那就是前提，它的等级先从目标里扣掉，装备和珠子围着剩下那部分配；
        //   ② 没指定 / 自动 —— 最后一步才挑，这里只是预留一个位上界，
        //      免得珠子去硬啃护石本来就能补的那几级。
        // 两个向量分开：
        //   · guide     = 池里真实存在的「最能补目标」的一颗（按档位/优先级加权），珠子优先时按它规划珠子；
        //   · charmBound = 剪枝上界。自动护石逐技能取池里最高等级（不要求同一颗），
        //     否则「最优那颗护石没给看破」会把别的护石能给看破的组合误剪掉。
        var guide = new int[n];
        var charmBound = new int[n];
        if (!string.IsNullOrWhiteSpace(opt.CharmName) && charmPool.Count > 0)
        {
            long cp0 = PackSkills(charmPool[0].Skills, idx);
            for (int g = 0; g < n; g++) guide[g] = Lv(cp0, g);
            Array.Copy(guide, charmBound, n);
            gctx.CharmGuide = guide;
        }
        else
        {
            int bestScore = -1;
            foreach (var c in charmPool)
            {
                long cp = PackSkills(c.Skills, idx);
                int score = 0;
                for (int g = 0; g < n; g++)
                {
                    int lv = Lv(cp, g);
                    if (lv > charmBound[g]) charmBound[g] = lv;
                    score += gctx.Weight[g] * Math.Min(goals[g].Level, lv);
                }
                if (score <= bestScore) continue;
                bestScore = score;
                for (int g = 0; g < n; g++) guide[g] = Lv(cp, g);
            }
            gctx.CharmGuide = guide;
        }
        gctx.CharmBound = charmBound;

        // 装备该补的技能：自动护石时就是目标本身；指定护石时先扣掉护石已经给的那几级，
        // 否则「护石给 3 级加护」还会选一堆加护件，最后顶到 Lv5 溢出两级。
        // （超出目标的那部分等级也不再算装备的贡献，见 BuildCandidates 里的「有效技能和」）
        bool charmLocked = !string.IsNullOrWhiteSpace(opt.CharmName) && charmPool.Count > 0;
        var effGoal = new int[n];
        for (int g = 0; g < n; g++)
            effGoal[g] = gctx.IsSetBonus[g] ? 0
                : Math.Max(0, goals[g].Level - (charmLocked ? guide[g] : 0));

        if (log != null)
        {
            log.Kv($"R{minRarity} 第{pass + 1}遍 护石口径",
                   charmLocked
                       ? $"指定护石「{charmPool[0].Name}」先扣等级，guide=[{string.Join(",", guide)}]"
                       : $"自动护石最后补位，guide=[{string.Join(",", guide)}] 上界=[{string.Join(",", charmBound)}]");
            log.Kv($"R{minRarity} 第{pass + 1}遍 防具需补等级(effGoal)",
                   string.Join(", ", goals.Select((g, i) => $"{g.Skill}:{effGoal[i]}/{g.Level}")));
        }

        // 候选排序/保底用的档位权重：必须档 3、尽量档 1、添头 0。
        // 添头给 0 是有意的 —— 它「有了最好」，不该为它挤掉必须档的候选名额（保底仍会给它留 1 件）。
        var tierWeight = new int[n];
        for (int g = 0; g < n; g++)
            tierWeight[g] = gctx.IsSetBonus[g] ? 0
                : goals[g].Tier switch
                {
                    GoalTier.Must => 3,
                    GoalTier.Want => 1,
                    _ => 0,
                };
        var bonusOrder = new List<string>();
        var bonusIdxOf = new Dictionary<string, int>(StringComparer.Ordinal);

        // ── 结构性要求先定下来：套装技能目标 / 极意来源 = 「某系列至少穿几件」 ──
        // 这类目标不靠珠子和单件技能，只靠同系列件数，要在筛候选、规划珠子之前落下来
        // （珠子优先模式也一样），搜索范围立刻缩到这几套系列里，剩下的部位和孔位才拿去谈珠子。
        //
        // 但「尽量档」的套装目标本质是软目标：多个套装目标可能互相冲突（例如两个都要 3 件，
        // 五个部位根本装不下）。以前把它们全部当成硬件数前置，结果整轮搜索一个叶子都产不出来，
        // 界面显示「没有找到可行组合」。现在按优先级贪心挑选能同时放下的件数要求：
        // 先拿极意前置（当前这一遍需要的话）和必须档套装，再依次拿尽量档套装；
        // 放不下的尽量档不再硬凑，留给排序正常参与取舍，绝不因此清空结果。
        var reqBySlug = new Dictionary<string, int>(StringComparer.Ordinal);
        var skippedReqs = new List<string>();
        int usedPieces = 0;
        void RequireIfFits(string slug, int need, string label)
        {
            if (string.IsNullOrEmpty(slug) || need <= 0) return;
            int had = reqBySlug.TryGetValue(slug, out int old) ? old : 0;
            int next = Math.Max(had, need);
            if (usedPieces - had + next > Parts.Length)
            {
                skippedReqs.Add($"{label}(需{need}件)");
                return;
            }
            if (next != had)
            {
                reqBySlug[slug] = next;
                usedPieces += next - had;
            }
        }
        if (requireCap)
            foreach (var (slug, need) in gctx.CapReqs) RequireIfFits(slug, need, "极意前置:" + slug);
        for (int g = 0; g < n; g++)
        {
            if (!gctx.IsSetBonus[g] || goals[g].Tier != GoalTier.Must) continue;
            string slug = gctx.GoalBonusSlug[g];
            if (string.IsNullOrEmpty(slug) || !gctx.SetBonusBySlug.TryGetValue(slug, out var bto)) continue;
            int needPieces = 0;
            foreach (var r in bto.Ranks)
                if (r.Level >= goals[g].Level && (needPieces == 0 || r.Pieces < needPieces))
                    needPieces = r.Pieces;
            RequireIfFits(slug, needPieces, "必须:" + goals[g].Skill);
        }
        for (int g = 0; g < n; g++)
        {
            if (!gctx.IsSetBonus[g] || goals[g].Tier != GoalTier.Want) continue;
            string slug = gctx.GoalBonusSlug[g];
            if (string.IsNullOrEmpty(slug) || !gctx.SetBonusBySlug.TryGetValue(slug, out var bto)) continue;
            int needPieces = 0;
            foreach (var r in bto.Ranks)
                if (r.Level >= goals[g].Level && (needPieces == 0 || r.Pieces < needPieces))
                    needPieces = r.Pieces;
            RequireIfFits(slug, needPieces, "尽量:" + goals[g].Skill);
        }

        // 目标里的套装技能 / 极意来源 → 候选排序要优先放进它对应的件
        var goalBonusSlugs = new HashSet<string>(StringComparer.Ordinal);
        for (int g = 0; g < n; g++)
            if (gctx.IsSetBonus[g] && !string.IsNullOrEmpty(gctx.GoalBonusSlug[g]))
                goalBonusSlugs.Add(gctx.GoalBonusSlug[g]);
        foreach (var slug in reqBySlug.Keys) goalBonusSlugs.Add(slug);

        // 上限解锁的其它可选来源（不只是首选那一个）：想要「挑战者 Lv7」却没把碎龙 / 黑龙系列
        // 放进候选前 46，搜索永远凑不出极意。没有极意目标时绝不能加 —— 否则黑龙件
        // 会无条件顶到最前面（它们普遍 4-4-4，珠子优先模式就被孔多的件霸榜了）。
        if (gctx.CapReqs.Count > 0)
        {
            for (int g = 0; g < n; g++)
            {
                // 只有目标超过基础上限的技能，才需要把它的极意套装拉进优先候选；
                // 目标在基础上限以内时，解锁套装只是普通可选件，不该占优先名额。
                if (goals[g].Level <= gctx.BaseMax[g]) continue;
                foreach (var u in gctx.CapUnlocks[g])
                    if (db.SetBonusByName.TryGetValue(u.Bonus, out var cu))
                        goalBonusSlugs.Add(cu.Slug);
            }
            foreach (var u in gctx.UnlockAll)
                if (db.SetBonusByName.TryGetValue(u.Bonus, out var au))
                    goalBonusSlugs.Add(au.Slug);
        }

        // 珠子优先：先按「护石之外全交给珠子」把珠子挑出来，再看这些珠子要什么等级的孔，
        // 然后拿这份孔位需求去筛装备候选。顺序反了就成了「看孔猜珠子」。
        // 护石只是预留一个位上界，具体哪一颗等五件定完再挑。
        int[]? slotNeed = null;
        int slotQuota = 0;
        if (opt.Mode == LoadoutMode.DecoFirst)
        {
            var planNeed = new int[n];
            for (int g = 0; g < n; g++)
                planNeed[g] = gctx.IsSetBonus[g] ? 0 : Math.Max(0, goals[g].Level - guide[g]);

            var planned = PlanDecos(planNeed, decos, n, gctx.Weight);
            if (planned.Count > 0)
            {
                slotNeed = new int[5];
                foreach (var d in planned) slotNeed[Math.Clamp(d.Slot, 1, 4)]++;
                // 每件该承担几颗珠：总需求摊到五个部位（向上取整，至少 1）
                slotQuota = Math.Max(1, (planned.Count + Parts.Length - 1) / Parts.Length);
            }
            if (log != null)
            {
                log.Kv($"R{minRarity} 第{pass + 1}遍 珠子优先规划",
                       $"预选珠子={planned.Count} 槽位需求(1..4)={(slotNeed == null ? "(无)" : $"{slotNeed[1]}/{slotNeed[2]}/{slotNeed[3]}/{slotNeed[4]}")} " +
                       $"每件承担={slotQuota} 预选=[{string.Join("、", planned.Select(d => d.Name))}]");
            }
        }
        else if (log != null)
        {
            log.Kv($"R{minRarity} 第{pass + 1}遍 结构性件数要求",
                   reqBySlug.Count == 0
                       ? "(无)"
                       : string.Join(", ", reqBySlug.Select(kv => $"{kv.Key}>={kv.Value}")));
        }
        if (log != null && skippedReqs.Count > 0)
            log.Kv($"R{minRarity} 第{pass + 1}遍 结构性要求取舍",
                   "五个部位放不下，改为软目标参与排序: " + string.Join("、", skippedReqs));

        var cands = BuildCandidates(db, idx, n, opt.MaxPiecesPerPart, opt.MaxArmorRarity, minRarity,
                                    bonusOrder, bonusIdxOf, goalBonusSlugs, opt.Mode, slotNeed, slotQuota, effGoal,
                                    tierWeight,
                                    opt.ExcludedSkills, opt.CraftableArmor, opt.ExcludedPieces);
        if (log != null)
        {
            log.Kv($"R{minRarity} 第{pass + 1}遍 候选构建后",
                   string.Join(", ", Parts.Select((p, i) => $"{PartLabel(p)}={cands[i].Count}")));
            if (reqBySlug.Count > 0)
                log.Kv($"R{minRarity} 第{pass + 1}遍 结构性件数要求",
                       string.Join(", ", reqBySlug.Select(kv => $"{kv.Key}>={kv.Value}")));
        }
        if (cands.Any(c => c.Count == 0))
        {
            log?.Kv($"R{minRarity} 第{pass + 1}遍 提前返回",
                    "候选构建后有空部位：" + string.Join(", ", Parts.Select((p, i) => $"{PartLabel(p)}={cands[i].Count}")));
            return outList;     // 某部位没有可用件
        }

        // 等价件合并 + 支配剪枝：同一部位里「目标技能、孔位、套装、白带词条、防御」都不占优的件，
        // 换成占了优的那件不会更差，直接删掉。取消时间预算后这是压住上亿叶子的第一道闸。
        var builtCounts = cands.Select(c => c.Count).ToArray();
        cands = DedupCandidates(cands);
        var dedupCounts = cands.Select(c => c.Count).ToArray();
        cands = PruneCandidates(cands, opt.Mode, n);
        if (log != null)
        {
            log.Kv($"R{minRarity} 第{pass + 1}遍 候选数量变化",
                   $"构建后={string.Join("/", builtCounts)} 去重后={string.Join("/", dedupCounts)} " +
                   $"剪枝后={string.Join("/", cands.Select(c => c.Count))}（顺序：头/胸/腕/腰/腿）");
            for (int pi = 0; pi < Parts.Length; pi++)
            {
                var part = Parts[pi];
                log.Items($"候选[{PartLabel(part)}]共{cands[pi].Count}件",
                          cands[pi].Select(c =>
                              $"{c.Name} 槽=[{string.Join("-", c.Slots)}] 防御={c.Defense} " +
                              $"目标技能=[{GrantText(c.G, goals, n)}] 套装={c.SetName}{(c.BonusName.Length > 0 ? $"({c.BonusName})" : "")} " +
                              $"目标外等级={c.Waste}"));
            }
        }
        if (cands.Any(c => c.Count == 0))
        {
            log?.Kv($"R{minRarity} 第{pass + 1}遍 提前返回",
                    "去重/剪枝后有空部位：" + string.Join(", ", Parts.Select((p, i) => $"{PartLabel(p)}={cands[i].Count}")));
            return outList;     // 剪枝把某部位剪空了（不该发生，保底）
        }

        // 件数要求（必穿几件）落到 bonusIdx 上：搜索只追技能等级，本身不会主动把同一系列凑齐，
        // 所以「碎龙系列至少 3 件 / 雪崩系列 4 件」要在 DFS 里当成必须留够部位的硬约束。
        // 候选里一件都没有的系列凑不出来，只能放弃（走第二遍放开版 / 结果提示里说明）。
        var capReqs = new List<(int Idx, int Need)>();
        foreach (var (slug, need) in reqBySlug)
            if (bonusIdxOf.TryGetValue(slug, out int bi0))
                capReqs.Add((bi0, need));

        // remain[pi][g]：从部位 pi 到 4，单件能给技能 g 的最大等级之和
        var remain = new int[Parts.Length][];
        for (int pi = 0; pi < Parts.Length; pi++)
        {
            remain[pi] = new int[n];
            for (int g = 0; g < n; g++)
            {
                if (gctx.IsSetBonus[g]) continue;            // 套装技能不来自单件，上界无意义
                int m = 0;
                for (int k = pi; k < Parts.Length; k++)
                {
                    int best = 0;
                    foreach (var c in cands[k]) best = Math.Max(best, Lv(c.G, g));
                    m += best;
                }
                remain[pi][g] = m;
            }
        }

        // remainSlots[pi]：从部位 pi 到 4，这些件最多能带多少个孔
        // （每孔最多补 1 级某技能，所以它同时也是「珠子最多还能补几级」的上界）
        var remainSlots = new int[Parts.Length + 1];
        for (int k = Parts.Length - 1; k >= 0; k--)
        {
            int best = 0;
            foreach (var c in cands[k]) best = Math.Max(best, c.Slots.Length);
            remainSlots[k] = remainSlots[k + 1] + best;
        }

        // 全空间节点保险：默认 0 = 不限（用户要求穷举求最优，靠「停止计算」按钮兜底）。
        // 诊断工具可以给个值把耗时钉住。
        int nodeLimit = opt.NodeLimit;
        // 结果池分两层：达成必须档的单独一池，缺口的另一池。
        // 不再「先到先得 + 满了就 return」，改成"池满后按排名挤掉最差"：
        // 池内始终按 Compare 升序排好，[^1] 就是当前最差的一套，新方案只有比它更好才进来。
        // 这样内存只占 400 套，又不会出现"前 400 套刚好都不如后面第 401 套"的次优 ——
        // 结果就是这个候选池里真正最好的那些。
        const int okLimit = 400;
        const int looseLimit = 200;
        const int fitLimit = 120;

        var gate = new object();
        var decosBySlot = BucketBySlot(decos);

        static bool PushBest(List<LoadoutResult> pool, int keep, LoadoutResult r)
        {
            // 池满时先用最靠前的那一级（必须档没达成的项数）把明显的劣解否掉，
            // 只有这一级打平才走完整 Compare —— 这段在每个达标叶子上都要跑，
            // 顺序反了就会变成「每个叶子都先做一遍完整排名」。注意只能拿第一级预筛：
            // 后面几级（必须/尽量逐项、溢出）之间是字典序，单看某一级会误杀更优解。
            if (pool.Count >= keep)
            {
                var worst = pool[^1];
                if (r.MustUnmet > worst.MustUnmet) return false;
                if (LoadoutResult.Compare(r, worst) >= 0) return false;
            }
            int at = pool.BinarySearch(r, ResultCmp);
            if (at < 0) at = ~at;
            pool.Insert(at, r);
            if (pool.Count > keep) pool.RemoveAt(pool.Count - 1);
            return true;
        }

        static bool PushBestFit(List<LoadoutResult> pool, int keep, LoadoutResult r)
        {
            if (pool.Count >= keep)
            {
                var worst = pool[^1];
                if (r.SlotWaste > worst.SlotWaste) return false;
                if (r.SlotWaste == worst.SlotWaste &&
                    LoadoutResult.Compare(r, worst) >= 0) return false;
            }
            int at = pool.BinarySearch(r, SlotFitCmp);
            if (at < 0) at = ~at;
            pool.Insert(at, r);
            if (pool.Count > keep) pool.RemoveAt(pool.Count - 1);
            return true;
        }

        // 一个头部件的整棵子树。头部件固定后，五种部位的组合就互不相干了，
        // 按头部件切成几十份并行跑 —— 这是取消时间预算以后唯一能把上亿叶子压进可等范围的办法。
        void RunBranch(int first)
        {
            var picked = new Cand[Parts.Length];
            var setCounts = new int[Math.Max(1, bonusOrder.Count)];
            var myOk = new List<LoadoutResult>();
            var myFit = new List<LoadoutResult>();
            var myLoose = new List<LoadoutResult>();
            long nodes = 0;
            // 本分支上一次「找到更好的方案」的节点位置。候选按贡献排过序，好的组合在前头，
            // 跑到很后面还一直是老几套，说明这棵子树里已经没有更好的了 —— 见下面的收敛判定。
            long lastNice = 0;


            void Dfs(int pi, long pack, int slotCount)
            {
                // 每 16k 个节点才查一次表与回调：Stopwatch 读属性和委托调用都不便宜，
                // 每个节点都查会让搜索本身慢一截。16k 的间隔对「停止」响应也够快（毫秒级）。
                long local = ++nodes;
                if ((local & 0x3FFF) == 0)
                {
                    // 节点总数按 16k 一档累加（原子操作不用落在每个节点上），进度里的数字够用
                    Interlocked.Add(ref ctx.Nodes, 0x4000);
                    long ms = sw.ElapsedMilliseconds;
                    if (budgetMs > 0 && ms > budgetMs) { ctx.TimedOut = true; return; }
                    if (nodeLimit > 0 && nodes > nodeLimit) { ctx.TimedOut = true; return; }
                    onProgress?.Invoke(new LoadoutProgress(
                        Volatile.Read(ref ctx.Nodes), myOk.Count + myLoose.Count, ms, pass));
                    if (shouldStop != null && shouldStop()) { ctx.Cancelled = true; return; }

                    // 收敛判定（取消时间预算后的兜底）：本分支已经攒到足够的达标方案，
                    // 又连着二十万个组合都没能挤进自己的前 400，再搜下去只是重复「比最差的还差」。
                    // 候选是按贡献降序排的，好组合集中在前段，所以这里停下来的结果与穷举到底基本一致。
                    // 一口气都没攒到达标方案的分支，阈值放得很宽（一百二十万），尽量替用户把"真的无解"证完。
                    // 只停这一支；ctx.Converged 只用来汇报「这次不是穷举到底」，不再打断其它并行分支。
                    if (myOk.Count >= 30 ? local - lastNice > 200_000 : local > 1_200_000)
                    {
                        ctx.Converged = true;
                        return;
                    }
                }

                if (pi == Parts.Length)
                {
                    // 叶子处再校一次件数：凑不齐极意的组合不产出（第一遍才校）
                    foreach (var (ci, cn) in capReqs)
                        if (setCounts[ci] < cn) return;

                    // 叶子最贵的是 TryBuild（建槽位池、回填珠子），所以先用一组必要条件把它挡在门外。
                    // 判据和 TryBuild 里的一致，只是提前到这里：每叶不到 1μs，能省掉后面几十 μs 的规划。
                    Span<int> cover = stackalloc int[5];              // 各等级孔位有几个
                    foreach (var p in picked)
                        foreach (int s in p.Slots) if (s >= 1 && s <= 4) cover[s]++;
                    foreach (int s in weaponSlots) if (s >= 1 && s <= 4) cover[s]++;
                    int slotTotal = slotCount + weaponSlots.Length;

                    for (int g = 0; g < n; g++)
                    {
                        if (gctx.IsSetBonus[g] || goals[g].Tier != GoalTier.Must) continue;
                        // 护石最后才挑、上界要取「任意一颗池里护石最多能给几级」，不能拿某一颗的等级当上限
                        int needG = goals[g].Level - (Lv(pack, g) + charmBound[g]);
                        if (needG <= 0) continue;
                        if (needG > gctx.SkillStock[g]) return;        // 库存里能补的等级都不够
                        int capG = 0;                                   // 现有孔位最多补几级（4 级孔能插 +2 珠）
                        for (int L = 1; L <= 4; L++) capG += cover[L] * gctx.SlotGain[g][L];
                        if (needG > capG) return;
                    }

                    var r = TryBuild(gctx, picked, charmPool, weaponName, weaponDef,
                                     weaponSlots, decos, decosBySlot, opt, setCounts, bonusOrder, ctx);
                    if (r == null) return;
                    if (r.MustOk)
                    {
                        if (PushBest(myOk, okLimit, r)) lastNice = local;
                        if (myFit.Count < fitLimit || r.SlotWaste <= myFit[^1].SlotWaste)
                            PushBestFit(myFit, fitLimit, r);
                    }
                    // 缺口池只是兜底展示，粗筛一下：比池里最差的那套还差就别算了（Compare 不便宜）
                    else if (myOk.Count == 0 &&
                             (myLoose.Count < looseLimit || r.MustUnmet <= myLoose[^1].MustUnmet))
                        PushBest(myLoose, looseLimit, r);
                    return;
                }

                // 剪枝：剩下的部位全给这个系列也凑不够，就别往下走了
                if (capReqs.Count > 0)
                {
                    int left = Parts.Length - pi;
                    foreach (var (ci, cn) in capReqs)
                        if (setCounts[ci] + left < cn) return;
                }

                // 上界剪枝：只对「必须档」动手 —— 达不到就必须整批淘汰，剪掉天经地义。
                //   · 其余目标是软目标（尽量 / 添头），差几级也照样要出方案：不能在这里按目标判死，
                //     否则「软目标谁都给不了」时所有组合被剪光，界面会显示「没有找到可行组合」；
                //   · 套装技能目标不参与：它靠件数触发，单件技能上界估不出件数；
                //   · 珠子优先时「件自带技能」不进上界（那个模式下衣服基本不挑技能），pieceBound 记 0；
                //   · 剩余孔位的补级能力按「一个孔最多补几级该技能」算（4 级孔能插 +2 珠），并按库存封顶。
                {
                    int slotsPossible = slotCount + weaponSlots.Length + remainSlots[pi];
                    for (int g = 0; g < n; g++)
                    {
                        if (gctx.IsSetBonus[g] || goals[g].Tier != GoalTier.Must) continue;
                        int pieceBound = opt.Mode == LoadoutMode.DecoFirst ? 0 : remain[pi][g];
                        int need = goals[g].Level - (Lv(pack, g) + charmBound[g]);
                        if (need <= 0) continue;
                        int decoCap = Math.Min(gctx.SkillStock[g], slotsPossible * gctx.SlotGain[g][4]);
                        if (need > pieceBound + decoCap) return;
                    }
                }

                // 件数前置的逐件过滤：某系列已经「剩几个部位就还差几件」时，这一件必须就是那个系列，
                // 否则后面全填满也凑不够 —— 直接跳过，不进去递归一轮再被入口剪掉。
                int leftNow = Parts.Length - pi;
                foreach (var c in cands[pi])
                {
                    if (capReqs.Count > 0)
                    {
                        bool fits = true;
                        foreach (var (ci, cn) in capReqs)
                        {
                            int after = setCounts[ci] + (c.BonusIdx == ci ? 1 : 0);
                            if (after + leftNow - 1 < cn) { fits = false; break; }
                        }
                        if (!fits) continue;
                    }
                    picked[pi] = c;
                    if (c.BonusIdx >= 0) setCounts[c.BonusIdx]++;
                    // 件与件之间的技能等级累计也封顶，否则「看破+3」会被重复计入
                    Dfs(pi + 1, AddCapped(pack, c.G, gctx.Caps, n), slotCount + c.Slots.Length);
                    if (c.BonusIdx >= 0) setCounts[c.BonusIdx]--;
                    // 超时 / 节点上限 / 用户停止 / 这棵子树已收敛 —— 四种情况都直接收工
                    if (ctx.TimedOut || ctx.Cancelled || ctx.Converged) return;
                }
            }

            var head = cands[0][first];
            picked[0] = head;
            if (head.BonusIdx >= 0) setCounts[head.BonusIdx]++;
            Dfs(1, AddCapped(0, head.G, gctx.Caps, n), head.Slots.Length);

            // 节点数按「每 16k 报一次 + 收尾补余数」累计，进度里的数字够用且不用原子操作每个节点
            Interlocked.Add(ref ctx.Nodes, (int)(nodes & 0x3FFF));

            // 汇总到全局池：只在锁里做几百级别的二分插入，不占搜索热路径
            lock (gate)
            {
                foreach (var r in myOk) PushBest(outList, okLimit, r);
                foreach (var r in myFit) PushBestFit(fitList, fitLimit, r);
                foreach (var r in myLoose) PushBest(outLoose, looseLimit, r);
            }
        }

        int degrees = Math.Min(cands[0].Count, Math.Max(1, Environment.ProcessorCount));
        if (log != null)
        {
            log.Kv($"R{minRarity} 第{pass + 1}遍 搜索启动",
                   $"首部位候选={cands[0].Count} 并行度={degrees} 件数硬约束=" +
                   (capReqs.Count == 0
                       ? "(无)"
                       : string.Join(", ", capReqs.Select(r => $"{r.Idx}:>={r.Need}"))));
        }
        if (degrees <= 1)
            for (int i = 0; i < cands[0].Count; i++) RunBranch(i);
        else
            Parallel.For(0, cands[0].Count,
                         new ParallelOptions { MaxDegreeOfParallelism = degrees },
                         RunBranch);

        // 一套达标的都没有（真的凑不出来）：把缺口最小的那些交出去，界面上会说明差在哪
        int okCount = outList.Count;
        if (outList.Count == 0) outList.AddRange(outLoose);
        if (log != null)
        {
            log.Kv($"R{minRarity} 第{pass + 1}遍 搜索结束",
                   $"耗时={sw.ElapsedMilliseconds}ms 节点={ctx.Nodes} 达标池={okCount} " +
                   $"返回={outList.Count} 收敛={ctx.Converged} 超时={ctx.TimedOut} 取消={ctx.Cancelled} " +
                   $"兜底缺口池={outLoose.Count}");
        }
        return outList;
    }

    /// <summary>「填珠 + 挑护石」的结果：只跟五件的技能向量和孔位等级计数有关，可整套复用。</summary>
    sealed class GearPlan
    {
        public int[] FinalPack = Array.Empty<int>();
        public (int SlotIdx, DecoOpt Deco, string GainText)[] FinalAcc = Array.Empty<(int, DecoOpt, string)>();
        public int DecoWaste;
        public CharmDto Charm = null!;
        public long CharmPack;
        public int CharmGain;
        public int CharmWaste;
        public long FixedPack;
        public int[] EmptySorted = Array.Empty<int>();
        public int[] AllSlotsDesc = Array.Empty<int>();
    }

    /// <summary>
    /// 给定「五件技能向量 + 各等级孔的数量」，算这套该怎么插珠、最后戴哪颗护石。
    /// 返回 null = 必须档在孔位 / 库存上就补不满，这套防具直接淘汰。
    /// </summary>
    static GearPlan? BuildPlan(
        GoalCtx gctx, long gearPack, int c1, int c2, int c3, int c4,
        List<CharmDto> charmPool, List<DecoOpt> decos, int[][] decosBySlot, LoadoutOptions opt)
    {
        int n = gctx.N;
        var goals = gctx.Goals;
        var skillStock = gctx.SkillStock;
        var weight = gctx.Weight;
        var isSet = gctx.IsSetBonus;

        // 槽位池按等级升序（小槽先处理）：低等级珠先落到小槽，不会一上来就占掉大槽的容量。
        int total = c1 + c2 + c3 + c4;
        var levels = new int[total];
        int k = 0;
        for (int i = 0; i < c1; i++) levels[k++] = 1;
        for (int i = 0; i < c2; i++) levels[k++] = 2;
        for (int i = 0; i < c3; i++) levels[k++] = 3;
        for (int i = 0; i < c4; i++) levels[k++] = 4;

        bool charmLocked = !string.IsNullOrWhiteSpace(opt.CharmName) && charmPool.Count > 0;
        long lockedPack = charmLocked ? PackSkills(charmPool[0].Skills, gctx.Idx) : 0;

        int[] gearLv = new int[n];
        int[] noCharmNeed = new int[n];
        for (int g = 0; g < n; g++)
        {
            gearLv[g] = Lv(gearPack, g);
            // 套装技能不吃珠子：它的等级由同系列件数决定，need 恒为 0
            noCharmNeed[g] = isSet[g] ? 0 : Math.Max(0, goals[g].Level - gearLv[g]);
        }

        // 必须档是硬约束：哪怕把护石侧的上界（自动 = 池里任意一颗护石能给到的最高等级）也算上，
        // 这套防具的孔位/库存仍补不满的组合直接丢 —— 它不可能合格。
        // 软目标（尽量 / 添头）不在这里判死：它们本来就允许差几级，判死会让「软目标谁都给不了」时
        // 所有组合被丢光，界面只剩一句「没有找到可行组合」。
        // 孔位补级能力按「一个孔最多补几级该技能」算（4 级孔能插 +2/+3/+4 珠），不能按每孔 1 级。
        long lockedBase = charmLocked ? AddCapped(gearPack, lockedPack, gctx.Caps, n) : gearPack;
        for (int g = 0; g < n; g++)
        {
            if (isSet[g] || goals[g].Tier != GoalTier.Must) continue;
            int needG = charmLocked
                ? Math.Max(0, goals[g].Level - Lv(lockedBase, g))
                : noCharmNeed[g];
            int req = charmLocked ? needG : Math.Max(0, needG - gctx.CharmBound[g]);
            if (req <= 0) continue;
            if (req > skillStock[g]) return null;
            if (req > SlotCapacity(levels, 0, g, gctx.SlotGain, skillStock[g])) return null;
        }

        int[] initialQty = new int[decos.Count];
        for (int i = 0; i < decos.Count; i++) initialQty[i] = decos[i].Qty;

        // ── 自动护石：护石和珠子一起算 ──
        // 旧逻辑先把珠子往「目标 − 防具」里塞满，最后再拿缺口挑护石；这样一旦护石能给高等级，
        // 珠子已经提前占掉了同一项，护石再补就溢出，本该省下的珠子也没省。
        // 现在先枚举候选护石（含不戴），每颗都按「扣掉护石后还差多少」去填珠，再比较整套结果。
        int candCount = charmLocked ? 1 : charmPool.Count + 1;   // 自动：0 = 不戴，1.. = charmPool
        CharmDto bestCharm = new() { Name = "—" };
        long bestCharmPack = 0;
        int[]? bestNeed = null;
        FillResult? bestFill = null;
        PlanMetrics bestMetrics = default;

        for (int ci = 0; ci < candCount; ci++)
        {
            CharmDto c;
            long cp;
            if (charmLocked)
            {
                c = charmPool[0];
                cp = lockedPack;
            }
            else if (ci == 0)
            {
                c = new CharmDto { Name = "—" };
                cp = 0;
            }
            else
            {
                c = charmPool[ci - 1];
                if (c.Name == "—" && c.Skills.Count == 0) continue;
                cp = PackSkills(c.Skills, gctx.Idx);
            }

            long withCharm = AddCapped(gearPack, cp, gctx.Caps, n);
            var needC = new int[n];
            bool useful = false;
            for (int g = 0; g < n; g++)
            {
                needC[g] = isSet[g] ? 0 : Math.Max(0, goals[g].Level - Lv(withCharm, g));
                if (!isSet[g] && needC[g] < noCharmNeed[g]) useful = true;
            }
            // 自动护石里，对目标毫无帮助的护石直接跳过（不戴至少不会多出无关词条）
            if (!charmLocked && ci > 0 && !useful) continue;

            var qty = new int[decos.Count];
            Array.Copy(initialQty, qty, qty.Length);
            var rem = (int[])needC.Clone();
            var pack = new int[n];
            var acc = new List<(int, DecoOpt)>();
            GreedyFill(levels, rem, decos, decosBySlot, qty, acc, pack, n, weight);
            var fill = new FillResult
            {
                Acc = acc,
                Pack = pack,
                Rem = rem,
                Off = SumOffGoal(acc),
                SlotGap = SlotGapOf(levels, acc),
            };

            int charmWasteCand = Math.Max(0, c.Skills.Sum(s => s.Level) - SkillSum(cp, n));
            var metrics = EvaluatePlanMetrics(gctx, gearLv, cp, fill, needC, charmWasteCand);

            if (bestFill == null || ComparePlanMetrics(metrics, bestMetrics) < 0)
            {
                bestCharm = c;
                bestCharmPack = cp;
                bestNeed = needC;
                bestFill = fill;
                bestMetrics = metrics;
            }
        }

        // 自动/指定护石都已经定下，再按该护石的缺口精修一次珠子的浪费与溢出。
        var needFinal = bestNeed!;
        var finalFill = bestFill!;
        int greedyShortfall = 0;
        for (int g = 0; g < n; g++) greedyShortfall += finalFill.Rem[g];
        int greedyWaste = DecoWasteOf(finalFill.Acc, finalFill.Pack, needFinal, n);

        if (levels.Length > 0 &&
            ((greedyShortfall == 0 && greedyWaste > 0) || (greedyShortfall > 0 && greedyShortfall <= 4)))
        {
            var searchRem = (int[])needFinal.Clone();
            var searchPack = new int[n];
            var searchQty = new int[decos.Count];
            Array.Copy(initialQty, searchQty, searchQty.Length);
            var searchAcc = new List<(int, DecoOpt)>();
            var suffixGain = BuildSuffixGain(levels, gctx, n);
            int nodes = 0;
            int nodeLimit = greedyShortfall == 0 ? 2000 : 600;
            SearchFill(levels, searchRem, needFinal, searchPack, searchQty, decos, decosBySlot, searchAcc,
                       0, gctx, weight, suffixGain, ref nodes, nodeLimit, finalFill);
        }

        var finalAcc = finalFill.Acc;
        var finalPack = finalFill.Pack;

        // 珠子侧的浪费：相对「扣掉护石后的缺口」算目标词条溢出 + 目标外词条
        int decoWaste = DecoWasteOf(finalAcc, finalPack, needFinal, n);

        CharmDto charm = bestCharm;
        long charmPack = bestCharmPack;
        int charmWaste = Math.Max(0, charm.Skills.Sum(s => s.Level) - SkillSum(charmPack, n));
        long fixedPack = AddCapped(gearPack, charmPack, gctx.Caps, n);

        // 护石到底补上了几级（封顶之后算，避免把溢出算成贡献）
        int charmGain = 0;
        for (int g = 0; g < n; g++)
        {
            if (isSet[g]) continue;
            int gw = Math.Min(gctx.Caps[g], Lv(gearPack, g) + Lv(charmPack, g));
            charmGain += Math.Max(0, gw - Lv(gearPack, g));
        }

        // 珠子落位 + 空孔位（降序：告诉用户还有几个孔没插、都是几级）
        var usedSlot = new bool[total];
        var planAcc = new (int SlotIdx, DecoOpt Deco, string GainText)[finalAcc.Count];
        for (int i = 0; i < finalAcc.Count; i++)
        {
            var (si, d) = finalAcc[i];
            if (si >= 0 && si < total) usedSlot[si] = true;
            planAcc[i] = (si, d, GrantText(d.G, goals, n));
        }
        var empty = new int[total - finalAcc.Count];
        int ec = 0;
        for (int i = total - 1; i >= 0; i--)
            if (!usedSlot[i]) empty[ec++] = levels[i];
        var allSlots = new int[total];
        for (int i = 0; i < total; i++) allSlots[i] = levels[total - 1 - i];

        return new GearPlan
        {
            FinalPack = finalPack,
            FinalAcc = planAcc,
            DecoWaste = decoWaste,
            Charm = charm,
            CharmPack = charmPack,
            CharmGain = charmGain,
            CharmWaste = charmWaste,
            FixedPack = fixedPack,
            EmptySorted = empty,
            AllSlotsDesc = allSlots,
        };
    }

    /// <summary>五件凑齐后：结算套装技能、建槽位池、回填珠子、挑护石补位、产出方案。</summary>
    static LoadoutResult? TryBuild(
        GoalCtx gctx, Cand[] picked, List<CharmDto> charmPool,
        string weaponName, int weaponDef, int[] weaponSlots,
        List<DecoOpt> decos, int[][] decosBySlot, LoadoutOptions opt,
        int[] setCounts, List<string> bonusOrder, SearchCtx ctx)
    {
        int n = gctx.N;
        var goals = gctx.Goals;
        var isSet = gctx.IsSetBonus;

        // 五件自带的技能（不含护石）与白带词条
        long gearPack = 0;
        int gearWaste = 0;
        // 未封顶的原始装备等级：用于统计「多件叠加后超过实际上限」的浪费。
        // 例如雪崩头+阿斯特拉腕各给 2 级加护，合起来 4 级，但没解锁时上限只有 3 级。
        var rawGear = new int[n];
        for (int i = 0; i < picked.Length; i++)
        {
            gearPack = AddCapped(gearPack, picked[i].G, gctx.Caps, n);
            gearWaste += picked[i].Waste;
            for (int g = 0; g < n; g++)
                rawGear[g] += Lv(picked[i].G, g);
        }

        // 各等级孔的数量：整套最费钱的部分（填珠回溯 + 挑护石 + 建方案）只跟
        // 「五件的技能向量 + 各等级孔有几个」有关，跟具体是哪几件无关。
        // 实测数百万套组合里这两样只有一两万个不同取值 —— 按它缓存，命中一次省几十微秒。
        int c1 = 0, c2 = 0, c3 = 0, c4 = 0;
        foreach (int s in weaponSlots) { if (s == 1) c1++; else if (s == 2) c2++; else if (s == 3) c3++; else if (s == 4) c4++; }
        for (int i = 0; i < picked.Length; i++)
            foreach (int s in picked[i].Slots) { if (s == 1) c1++; else if (s == 2) c2++; else if (s == 3) c3++; else if (s == 4) c4++; }
        int coverCode = c1 + 32 * c2 + 1024 * c3 + 32768 * c4;

        if (!ctx.PlanCache.TryGetValue((gearPack, coverCode), out var plan))
        {
            plan = BuildPlan(gctx, gearPack, c1, c2, c3, c4, charmPool, decos, decosBySlot, opt);
            if (plan == null) return null;
            if (ctx.PlanCache.Count < 400_000) ctx.PlanCache[(gearPack, coverCode)] = plan;
        }

        int totalSlots = c1 + c2 + c3 + c4;
        // 槽位池按等级升序（同等级保持武器在前、防具按部位顺序），与 plan 里记的槽位下标一一对应
        var levels = new int[totalSlots];
        var hosts = new string[totalSlots];
        int hk = 0;
        for (int L = 1; L <= 4; L++)
        {
            foreach (int s in weaponSlots) if (s == L) { levels[hk] = L; hosts[hk] = weaponName; hk++; }
            for (int i = 0; i < picked.Length; i++)
                foreach (int s in picked[i].Slots) if (s == L) { levels[hk] = L; hosts[hk] = picked[i].Name; hk++; }
        }

        var finalPack = plan.FinalPack;
        var charm = plan.Charm;
        var charmPack = plan.CharmPack;
        gearWaste += plan.CharmWaste;
        var fixedPack = plan.FixedPack;
        int charmGain = plan.CharmGain;
        int decoWaste = plan.DecoWaste;

        // 即使没补满也返回（让用户看到差在哪）
        var decoList = new List<DecoAssignment>(plan.FinalAcc.Length);
        int slotWaste = 0;
        foreach (var (si, d, gainText) in plan.FinalAcc)
        {
            int gap = Math.Max(0, levels[si] - d.Slot);
            slotWaste += gap;
            decoList.Add(new DecoAssignment
            {
                HostName = hosts[si],
                SlotLevel = levels[si],
                DecoSlotLevel = d.Slot,
                DecoName = d.Name,
                GainText = gainText,
                Missing = false,
            });
        }

        var empty = new List<int>(plan.EmptySorted);
        var allSlots = new List<int>(plan.AllSlotsDesc);
        // 套装技能结算：α/β/γ 同系列混穿累加，穿够门槛才给等级
        var bonusHits = new List<SetBonusHit>();
        for (int bi = 0; bi < bonusOrder.Count && bi < setCounts.Length; bi++)
        {
            int setPieces = setCounts[bi];
            if (setPieces <= 0) continue;
            if (!gctx.SetBonusBySlug.TryGetValue(bonusOrder[bi], out var bto)) continue;
            int lv = bto.LevelFor(setPieces);
            if (lv <= 0) continue;

            int nextPieces = 0;
            foreach (var rk in bto.Ranks)
                if (rk.Level > lv && (nextPieces == 0 || rk.Pieces < nextPieces)) nextPieces = rk.Pieces;

            bonusHits.Add(new SetBonusHit
            {
                Name = bto.Name,
                Pieces = setPieces,
                Level = lv,
                MaxLevel = bto.Ranks.Count == 0 ? lv : bto.Ranks.Max(r => r.Level),
                NextPieces = nextPieces,
                Desc = bto.Desc,
            });
        }
        bonusHits.Sort((a, b) =>
        {
            int c = b.Level.CompareTo(a.Level);
            if (c != 0) return c;
            return string.CompareOrdinal(a.Name, b.Name);
        });

        var bonusLevel = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var h in bonusHits) bonusLevel[h.Name] = h.Level;

        // 最终技能 = 固定 + 珠子（同样按上限封顶，游戏里超过上限的等级不生效）
        // 顺便统计「技能从哪来」：装备侧（防具+护石+武器）贡献几级、珠子贡献几级，
        // 排序最后一级要靠它区分装备优先 / 珠子优先。
        var skills = new List<SkillAchievement>(n);
        int gearLevelSum = 0, decoLevelSum = 0;

        // 上限解锁（极意）判定：目标等级超过「没极意时的上限」，方案里就必须有对应套装技能；
        // 目标没超过基础上限时也不能直接用技能表满级，仍要按基础值封顶。
        // 例：精灵加护基础上限 3，目标 Lv3，装备堆到 4 级，没解锁时只按 3 级结算。
        var capEff = new int[n];
        Array.Copy(gctx.Caps, capEff, n);
        var capNotes = new List<string>();
        int capLocked = 0;
        for (int g = 0; g < n; g++)
        {
            if (isSet[g] || gctx.BaseMax[g] >= gctx.Caps[g]) continue;

            // 判定看「穿了几件」，不是套装技能的档位等级：
            // 游戏里套装技能的「LvN」其实就是「穿 N 件」（碎龙的真髓 Lv3 = 3 件），
            // 而我们库里的 ranks[].level 是档位序号（1..N），两者不是一回事。
            CapUnlockDto? hit = gctx.CapUnlocks[g]
                .FirstOrDefault(u => bonusHits.Any(h => h.Name == u.Bonus && h.Pieces >= u.Pieces));
            hit ??= gctx.UnlockAll
                .FirstOrDefault(u => bonusHits.Any(h => h.Name == u.Bonus && h.Pieces >= u.Pieces));

            int gain = gctx.Caps[g] - gctx.BaseMax[g];
            bool needsUnlock = goals[g].Level > gctx.BaseMax[g];
            if (hit == null)
            {
                capEff[g] = gctx.BaseMax[g];
                if (needsUnlock)
                {
                    capLocked++;
                    capNotes.Add($"{goals[g].Skill}：目标 Lv{goals[g].Level} 需要极意（上限 +{gain}），"
                               + $"本方案没有 {CapText(gctx.CapUnlocks[g])}，只能按 Lv{gctx.BaseMax[g]} 结算");
                }
            }
            else if (needsUnlock)
            {
                // 用户会问「为什么要穿这几件」：数一下其中自带技能与目标无关的件数，
                // 有就明说是为凑件数，没有就只陈述解锁来源 —— 别硬套「无关」这顶帽子。
                int dull = 0;
                for (int i = 0; i < picked.Length; i++)
                    if (picked[i].BonusName == hit.Bonus && picked[i].Waste > 0) dull++;

                string tail = dull > 0
                    ? $"；其中 {dull} 件自带的条目跟目标无关，是纯为凑件数才穿的（极意只能靠同系列件数触发）"
                    : "";
                capNotes.Add($"{goals[g].Skill}：上限 +{gain} 靠 {hit.Bonus} 凑够 {hit.Pieces} 件解锁{tail}");
            }
        }

        // 原始等级相对目标的溢出：除了最终显示等级超过目标，也包括「装备叠到 4 级但被基础上限截回 3 级」
        // 这种看不见的浪费。珠子补缺本身不会超目标，但双词条珠可能顺手把另一项顶过线，一并算进来。
        int overflow = 0;
        for (int g = 0; g < n; g++)
        {
            if (isSet[g] || goals[g].Tier == GoalTier.Bonus) continue;
            int rawLv = rawGear[g] + Lv(charmPack, g) + finalPack[g];
            overflow += Math.Max(0, rawLv - goals[g].Level);
        }

        for (int g = 0; g < n; g++)
        {
            int lv;
            int gearPart, decoPart;
            if (isSet[g])
            {
                bonusLevel.TryGetValue(goals[g].Skill, out int bl);
                lv = bl;                                   // 套装技能：只看件数，珠子补不了
                gearPart = bl;                             // 界面上归到「装备提供」
                decoPart = 0;
            }
            else
            {
                gearPart = Math.Min(capEff[g], Lv(fixedPack, g));
                decoPart = Math.Max(0, Math.Min(capEff[g] - gearPart, finalPack[g]));
                gearLevelSum += gearPart;
                decoLevelSum += decoPart;
                lv = Math.Min(capEff[g], Lv(fixedPack, g) + finalPack[g]);
            }
            skills.Add(new SkillAchievement
            {
                Name = goals[g].Skill,
                Level = lv,
                Target = goals[g].Level,
                Tier = goals[g].Tier,
                IsSetBonus = isSet[g],
                GearLevel = gearPart,
                DecoLevel = decoPart,
            });
        }

        // 按档位切开，交给 LoadoutResult.Compare 分段比：
        // 必须档先保命、尽量档比谁更接近、加分档只加分不扣分。
        var mustLv = new List<int>(); var mustTg = new List<int>();
        var wantLv = new List<int>(); var wantTg = new List<int>();
        for (int g = 0; g < n; g++)
        {
            if (goals[g].Tier == GoalTier.Must)
            {
                mustLv.Add(skills[g].Level); mustTg.Add(skills[g].Target);
            }
            else if (goals[g].Tier == GoalTier.Want)
            {
                wantLv.Add(skills[g].Level); wantTg.Add(skills[g].Target);
            }
        }

        var pieces = new List<LoadoutPiece>(picked.Length);
        for (int i = 0; i < picked.Length; i++)
        {
            pieces.Add(new LoadoutPiece
            {
                Part = picked[i].Part,
                PartCn = string.IsNullOrEmpty(picked[i].PartCn) ? PartsCn[i] : picked[i].PartCn,
                Name = picked[i].Name,
                Defense = picked[i].Defense,
                SlotText = picked[i].SlotText,
                SkillText = picked[i].SkillText,
                SetName = picked[i].SetName,
                BonusName = picked[i].BonusName,
            });
        }

        int def = picked.Sum(p => p.Defense) + weaponDef;
        return new LoadoutResult
        {
            WeaponName = weaponName,
            CharmName = charm.Name,
            CharmGain = charmGain,
            Pieces = pieces,
            Decorations = decoList,
            Skills = skills,
            Defense = def,
            SetBonusHits = bonusHits,
            EmptySlots = empty,
            AllSlots = allSlots,
            Mode = opt.Mode,
            GearLevelSum = gearLevelSum,
            DecoLevelSum = decoLevelSum,
            GearWaste = gearWaste,
            DecoWaste = decoWaste,
            SlotWaste = slotWaste,
            Overflow = overflow,
            // goals 已按档位 + 优先级排序，索引即处理顺序
            PriorityLevels = skills.Select(s => s.Level).ToArray(),
            PriorityTargets = skills.Select(s => s.Target).ToArray(),
            MustLevels = mustLv,
            MustTargets = mustTg,
            WantLevels = wantLv,
            WantTargets = wantTg,
            CapNotes = capNotes,
            CapLocked = capLocked,
        };
    }

    /// <summary>把解锁来源写成一句话，如「碎龙的真髓 Lv3（3 件） 或 碎龙之斗志 Lv2（4 件）」。</summary>
    static string CapText(List<CapUnlockDto> unlocks) =>
        string.Join(" 或 ", unlocks.Select(u => $"{u.Bonus} Lv{u.Level}（{u.Pieces} 件）"));

    static string GrantText(long g, List<SkillGoal> goals, int n)
    {
        var parts = new List<string>();
        for (int i = 0; i < n; i++)
        {
            int v = Lv(g, i);
            if (v > 0) parts.Add(goals[i].Skill + (v > 1 ? $" +{v}" : " +1"));
        }
        return parts.Count == 0 ? "—" : string.Join(" / ", parts);
    }

    // ── 详细日志辅助 ──

    static string PartLabel(string part)
    {
        int i = Array.IndexOf(Parts, part);
        return i >= 0 ? PartsCn[i] : part;
    }

    static string SkillListText(IEnumerable<ArmorSkillDto>? skills)
    {
        if (skills == null) return "";
        var list = skills.Select(s => $"{s.Name} Lv{s.Level}").ToList();
        return list.Count == 0 ? "—" : string.Join(" ", list);
    }

    static void LogNames(LoadoutSolveLog log, string title, IEnumerable<string>? names)
    {
        if (names == null)
        {
            log.Line($"  {title}: null（不限）");
            return;
        }
        var arr = names.OrderBy(x => x, StringComparer.Ordinal).ToList();
        log.Line($"  {title}: {arr.Count} 项");
        if (arr.Count == 0)
        {
            log.Line("    (空)");
            return;
        }
        for (int i = 0; i < arr.Count; i += 8)
            log.Line("    " + string.Join("、", arr.Skip(i).Take(8)));
    }

    static void LogResult(LoadoutSolveLog log, int rank, LoadoutResult r)
    {
        log.Line();
        log.Line($"■ 方案 #{rank}  【{r.BadgeText}】{(string.IsNullOrEmpty(r.AltTag) ? "" : $" [备选:{r.AltTag}]")} {r.Headline}");
        log.Kv("排序摘要",
               $"模式={r.Mode} 必须未达成={r.MustUnmet} 尽量未达成={r.WantUnmet} 全部达成={r.FullyMet} " +
               $"防御={r.Defense} 装备浪费={r.GearWaste} 珠子浪费={r.DecoWaste} 槽位浪费={r.SlotWaste} 溢出={r.Overflow} " +
               $"空孔等级和={r.EmptySlotLevels} 极意截断={r.CapLocked} 珠子数={r.DecoCount} 来源={r.SourceLine}");
        log.Kv("武器", r.WeaponName);
        log.Kv("护石", $"{r.CharmName}（补目标 {r.CharmGain} 级）");
        log.Kv("孔位", $"全部={r.SlotText} 空孔={r.EmptySlotText}");
        log.Kv("套装技能", r.BonusLine);
        log.Kv("目标摘要", r.PriorityLine);
        log.Items("防具", r.Pieces.Select(p =>
            $"{p.PartCn} {p.Name} | 套装={p.SetName}" +
            $"{(p.BonusName.Length > 0 ? $"({p.BonusName})" : "")} | 防御={p.Defense} | 槽=[{p.SlotText}] | 技能=[{p.SkillText}]"));
        log.Items("装饰品", r.Decorations.Select(d =>
            $"【槽{d.SlotLevel}】{d.DecoName}（需{d.DecoSlotLevel}级孔） → {d.HostName} 增益=[{d.GainText}]{(d.Missing ? "（库存缺失）" : "")}"));
        log.Items("目标达成", r.Skills.Select(s =>
            $"{s.Name} Lv{s.Level}/{s.Target} 档={s.Tier} 达标={s.Met} 装备侧={s.GearLevel} 珠子侧={s.DecoLevel} 套装技能={s.IsSetBonus}"));
        if (r.CapNotes.Count > 0)
            log.Items("上限解锁说明", r.CapNotes);
    }

    /// <summary>一颗珠子同时补上两项目标的额外奖励：等于省下一个孔。</summary>
    const int MultiHitBonus = 8_000;

    /// <summary>
    /// 把目标权重折算成「分层但可累加」的贪心分值：
    /// 必须档一档、尽量档一档、添头档一档，上层任意一级都压过下层，同层内再按顺序微调。
    /// 这样贪心会先顾必须档，但在同一档里按总收益挑珠子，而不是只盯着最上面那项一路满足到底。
    /// </summary>
    static int TierScore(int weight)
    {
        if (weight >= 1500) return 1_000_000 + weight;   // 必须档（2000 - 10*序号）
        if (weight >= 300) return 10_000 + weight;       // 尽量档（1000 - 10*序号）
        return 100 + weight;                             // 添头档（100）
    }

    /// <summary>
    /// 一颗珠子放进某个槽的评级，按四级字典序比较（<see cref="Compare"/>）：
    /// <list type="number">
    /// <item><b>Cover</b> 补上的缺口（按档位/优先级加权）；同分时多命中一项 +800。</item>
    /// <item><b>Off</b> 珠子带的、目标里根本没有的词条等级。孔位是稀缺资源，这条越少越好，
    ///       并且它压在「目标词条溢出」前面 —— 同样是浪费，宁可浪费在你点名的技能上，
    ///       也别浪费在「整备」「匠」「全开」这种你压根没提的词条上。</item>
    /// <item><b>Over</b> 目标词条补过头的加权等级。</item>
    /// <item><b>Gap</b> 4 级槽插 1 级珠那种「槽位等级被白白吃掉」的量。</item>
    /// </list>
    /// </summary>
    readonly struct DecoRank
    {
        public readonly int Cover, Off, Over, Gap;

        public DecoRank(int cover, int off, int over, int gap)
        {
            Cover = cover;
            Off = off;
            Over = over;
            Gap = gap;
        }

        /// <summary>补不上任何缺口：这颗珠子放进这个槽没有意义。</summary>
        public bool Empty => Cover <= 0;

        /// <summary>逐级比较，返回负 = a 更好。</summary>
        public static int Compare(DecoRank a, DecoRank b)
        {
            int c = b.Cover.CompareTo(a.Cover);
            if (c != 0) return c;
            c = a.Off.CompareTo(b.Off);
            if (c != 0) return c;
            c = a.Over.CompareTo(b.Over);
            if (c != 0) return c;
            return a.Gap.CompareTo(b.Gap);
        }
    }

    /// <summary>
    /// 给「某颗珠进某个槽」打分。缺口按优先级加权；多命中一项目标另加 <see cref="MultiHitBonus"/>；
    /// 目标外词条、目标词条溢出、大槽装小珠分别落在后三级上，按字典序比较。
    /// </summary>
    static DecoRank RankOf(DecoOpt d, int[] need, int n, int[] weight, int slotLevel)
    {
        int cover = 0, over = 0, hits = 0;
        for (int g = 0; g < n; g++)
        {
            int dg = Lv(d.G, g);
            if (dg <= 0) continue;
            int score = TierScore(weight[g]);
            int use = Math.Min(need[g], dg);
            if (use > 0) { cover += use * score; hits++; }
            if (dg > use) over += (dg - use) * score;          // 目标词条溢出：白占等级
        }
        if (cover == 0) return default;                            // 补不上任何缺口，不进候选

        int gap = Math.Max(0, slotLevel - d.Slot);

        int scored = cover + (hits >= 2 ? MultiHitBonus * (hits - 1) : 0);
        return new DecoRank(scored, d.OffGoal, over, gap);
    }

    /// <summary>
    /// 贪心填珠：每个槽放"这个槽位上最划算"的珠子，不回溯。
    /// 缺口按优先级加权，所以优先补最优先的目标，顺带兼顾后面的。
    /// 同分时先挑目标外词条少的，再挑槽位更贴合的（别让 2 级珠吃 4 级槽）。
    /// 用来快速判定绝大多数组合，失败了再交给 <see cref="Allocate"/> 回溯。
    /// </summary>
    /// <summary>
    /// 把珠子按「最高能插进几级孔」分桶：桶 L 里只放 d.Slot ≤ L 的珠子（含索引）。
    /// 回填珠子时按槽位等级取对应的桶，1 级孔只扫 1 级珠，不用每次都把几百颗珠子走一遍 ——
    /// 这段内循环每个方案都要跑几千次，分桶能直接砍掉一半以上的无效访问。
    /// </summary>
    static int[][] BucketBySlot(List<DecoOpt> decos)
    {
        var buckets = new int[5][];
        for (int L = 1; L <= 4; L++)
        {
            var list = new List<int>(decos.Count);
            for (int i = 0; i < decos.Count; i++)
                if (decos[i].Slot <= L) list.Add(i);
            buckets[L] = list.ToArray();
        }
        return buckets;
    }

    /// <summary>
    /// 贪心填珠：每一步从「所有还空着的孔位 × 所有还能用的珠子」里挑收益最高的那一手，
    /// 而不是按孔位从 1 级到 4 级、按目标从上到下轮流填。
    /// <para>
    /// 同分的珠子优先放进刚好能装下的最小孔位（不浪费大槽），并优先少带目标外词条、
    /// 少把目标词条补过头。这样双词条珠能同时补两项、大槽留给大珠，也不会因为
    /// 先满足排在前面的目标而把后面的收益全丢掉。
    /// </para>
    /// </summary>
    static bool GreedyFill(int[] levels, int[] need, List<DecoOpt> decos, int[][] bySlot, int[] qtyLeft,
                           List<(int, DecoOpt)> acc, int[] accPack, int n, int[] weight)
    {
        // 各等级孔位在 levels 里的 [cursor, end) 区间；levels 已按等级升序
        Span<int> cursor = stackalloc int[5];
        Span<int> end = stackalloc int[5];
        int p = 0;
        for (int L = 1; L <= 4; L++)
        {
            cursor[L] = p;
            while (p < levels.Length && Math.Clamp(levels[p], 1, 4) == L) p++;
            end[L] = p;
        }

        while (!AllNeededMet(need, n))
        {
            uint needMask = 0;
            for (int g = 0; g < n; g++) if (need[g] > 0) needMask |= 1u << g;

            int bestDeco = -1;
            int bestSlotLevel = 0;
            var bestRank = default(DecoRank);

            // 在「可用孔位等级」和「能插进去的珠子」之间全局挑最优一步。
            // 同一颗珠子能进小孔就不会先进大孔（gap 参与比较，小孔更优）。
            for (int L = 1; L <= 4; L++)
            {
                if (cursor[L] >= end[L]) continue;
                var idxs = bySlot[L];
                for (int k = 0; k < idxs.Length; k++)
                {
                    int i = idxs[k];
                    if (qtyLeft[i] <= 0) continue;
                    var d = decos[i];
                    if (d.Slot > L || (d.Mask & needMask) == 0) continue;

                    var rank = RankOf(d, need, n, weight, L);
                    if (rank.Empty) continue;

                    int cmp = bestDeco < 0 ? -1 : DecoRank.Compare(rank, bestRank);
                    bool better = bestDeco < 0 || cmp < 0
                        || (cmp == 0 && string.CompareOrdinal(d.Name, decos[bestDeco].Name) < 0);
                    if (!better) continue;
                    bestRank = rank;
                    bestDeco = i;
                    bestSlotLevel = L;
                }
            }

            if (bestDeco < 0) break;

            var bd = decos[bestDeco];
            int si = cursor[bestSlotLevel]++;
            for (int g = 0; g < n; g++)
            {
                int gain = Lv(bd.G, g);
                if (gain == 0) continue;
                need[g] -= Math.Min(need[g], gain);
                accPack[g] += gain;
            }
            qtyLeft[bestDeco]--;
            acc.Add((si, bd));
        }

        return AllNeededMet(need, n);
    }

    sealed class FillResult
    {
        public List<(int, DecoOpt)> Acc = new();
        public int[] Pack = Array.Empty<int>();
        public int[] Rem = Array.Empty<int>();
        public int Off;
        public int SlotGap;
    }

    /// <summary>累计高等级孔插低等级珠产生的等级差（3 级槽插 1 级珠记 2）。</summary>
    static int SlotGapOf(int[] levels, List<(int SlotIdx, DecoOpt Deco)> acc)
    {
        int gap = 0;
        foreach (var (si, d) in acc)
        {
            if (si < 0 || si >= levels.Length) continue;
            gap += Math.Max(0, levels[si] - d.Slot);
        }
        return gap;
    }

    static int SumOffGoal(List<(int, DecoOpt)> acc)
    {
        int s = 0;
        foreach (var (_, d) in acc) s += d.OffGoal;
        return s;
    }

    /// <summary>一套「防具 + 护石 + 珠子」方案在填珠完成后的指标，用来比较不同护石候选。</summary>
    readonly struct PlanMetrics
    {
        public readonly int MustUnmetLv;
        public readonly long MustCoverW;
        public readonly long WantCoverW;
        public readonly int RawOverNonBonus;
        public readonly int OverNonBonus;
        public readonly int BonusCover;
        public readonly int DecoWaste;
        public readonly int SlotGap;
        public readonly int DecoCount;
        public readonly int CharmWaste;

        public PlanMetrics(int mustUnmetLv, long mustCoverW, long wantCoverW,
                           int rawOverNonBonus, int overNonBonus, int bonusCover,
                           int decoWaste, int slotGap, int decoCount, int charmWaste)
        {
            MustUnmetLv = mustUnmetLv;
            MustCoverW = mustCoverW;
            WantCoverW = wantCoverW;
            RawOverNonBonus = rawOverNonBonus;
            OverNonBonus = overNonBonus;
            BonusCover = bonusCover;
            DecoWaste = decoWaste;
            SlotGap = slotGap;
            DecoCount = decoCount;
            CharmWaste = charmWaste;
        }
    }

    static PlanMetrics EvaluatePlanMetrics(GoalCtx gctx, int[] gearLv, long charmPack,
                                           FillResult fill, int[] need, int charmWaste)
    {
        int n = gctx.N;
        int mustUnmet = 0;
        long mustCoverW = 0, wantCoverW = 0;
        int rawOverNonBonus = 0, overNonBonus = 0, bonusCover = 0;

        for (int g = 0; g < n; g++)
        {
            if (gctx.IsSetBonus[g]) continue;
            int raw = gearLv[g] + Lv(charmPack, g) + fill.Pack[g];
            int lv = Math.Min(gctx.Caps[g], raw);
            int target = gctx.Goals[g].Level;
            int cover = Math.Min(lv, target);
            int over = Math.Max(0, lv - target);
            int rawOver = Math.Max(0, raw - target);

            switch (gctx.Goals[g].Tier)
            {
                case GoalTier.Must:
                    mustUnmet += Math.Max(0, target - lv);
                    mustCoverW += (long)cover * gctx.Weight[g];
                    rawOverNonBonus += rawOver;
                    overNonBonus += over;
                    break;
                case GoalTier.Want:
                    wantCoverW += (long)cover * gctx.Weight[g];
                    rawOverNonBonus += rawOver;
                    overNonBonus += over;
                    break;
                default:
                    bonusCover += cover;
                    break;
            }
        }

        return new PlanMetrics(mustUnmet, mustCoverW, wantCoverW,
                               rawOverNonBonus, overNonBonus, bonusCover,
                               DecoWasteOf(fill.Acc, fill.Pack, need, n),
                               fill.SlotGap,
                               fill.Acc.Count, charmWaste);
    }

    /// <summary>比较两套含护石的方案（返回负 = A 更好）：先必须档，再尽量档总收益，再压溢出、添头与浪费。</summary>
    static int ComparePlanMetrics(PlanMetrics a, PlanMetrics b)
    {
        int c = a.MustUnmetLv.CompareTo(b.MustUnmetLv);
        if (c != 0) return c;
        c = b.MustCoverW.CompareTo(a.MustCoverW);
        if (c != 0) return c;
        c = b.WantCoverW.CompareTo(a.WantCoverW);
        if (c != 0) return c;
        // 游戏里技能等级会被上限截断，但「装上去实际超过目标」的原始等级同样是浪费：
        // 护石给了 5 级看破、珠子又先塞 5 级，原始等级 10 对目标 7 就该被压下去。
        c = a.RawOverNonBonus.CompareTo(b.RawOverNonBonus);
        if (c != 0) return c;
        c = a.OverNonBonus.CompareTo(b.OverNonBonus);
        if (c != 0) return c;
        c = b.BonusCover.CompareTo(a.BonusCover);
        if (c != 0) return c;
        c = a.DecoWaste.CompareTo(b.DecoWaste);
        if (c != 0) return c;
        c = a.SlotGap.CompareTo(b.SlotGap);
        if (c != 0) return c;
        // 同样技能结果下珠子越少越好：护石能顶 5 级看破，就不该再让珠子去顶那 5 级
        c = a.DecoCount.CompareTo(b.DecoCount);
        if (c != 0) return c;
        return a.CharmWaste.CompareTo(b.CharmWaste);
    }

    static int OverAll(int[] pack, int[] need, int n)
    {
        int s = 0;
        for (int g = 0; g < n; g++)
            if (pack[g] > need[g]) s += pack[g] - need[g];
        return s;
    }

    static int OverNonBonus(int[] pack, int[] need, GoalCtx gctx, int n)
    {
        int s = 0;
        for (int g = 0; g < n; g++)
        {
            if (gctx.IsSetBonus[g] || gctx.Goals[g].Tier == GoalTier.Bonus) continue;
            if (pack[g] > need[g]) s += pack[g] - need[g];
        }
        return s;
    }

    static int BonusCover(int[] pack, int[] need, GoalCtx gctx, int n)
    {
        int s = 0;
        for (int g = 0; g < n; g++)
        {
            if (gctx.Goals[g].Tier != GoalTier.Bonus) continue;
            s += Math.Min(pack[g], need[g]);
        }
        return s;
    }

    /// <summary>
    /// 比较两套插珠结果（返回负 = A 更好）。
    /// 和贪心填珠用同一套层级口径：必须档先看还差多少级，再看尽量档的总加权达成，
    /// 然后才比溢出、添头、目标外词条与珠子颗数。
    /// 同一档里按「总收益」比，而不是把排在前面的目标逐项压倒后面的目标。
    /// </summary>
    static int CompareFill(int[] remA, int[] packA, int offA, int countA, int gapA,
                           int[] remB, int[] packB, int offB, int countB, int gapB,
                           int[] need, GoalCtx gctx, int[] weight, int n)
    {
        int mustRemA = 0, mustRemB = 0;
        int wantRemA = 0, wantRemB = 0;
        long mustWRemA = 0, mustWRemB = 0;
        long wantWRemA = 0, wantWRemB = 0;
        for (int g = 0; g < n; g++)
        {
            if (gctx.IsSetBonus[g]) continue;
            if (gctx.Goals[g].Tier == GoalTier.Must)
            {
                mustRemA += remA[g]; mustRemB += remB[g];
                mustWRemA += (long)remA[g] * weight[g];
                mustWRemB += (long)remB[g] * weight[g];
            }
            else if (gctx.Goals[g].Tier == GoalTier.Want)
            {
                wantRemA += remA[g]; wantRemB += remB[g];
                wantWRemA += (long)remA[g] * weight[g];
                wantWRemB += (long)remB[g] * weight[g];
            }
        }

        int c = mustRemA.CompareTo(mustRemB);
        if (c != 0) return c;
        c = mustWRemA.CompareTo(mustWRemB);
        if (c != 0) return c;
        c = wantWRemA.CompareTo(wantWRemB);
        if (c != 0) return c;
        c = wantRemA.CompareTo(wantRemB);
        if (c != 0) return c;

        c = OverNonBonus(packA, need, gctx, n).CompareTo(OverNonBonus(packB, need, gctx, n));
        if (c != 0) return c;

        c = BonusCover(packB, need, gctx, n).CompareTo(BonusCover(packA, need, gctx, n));
        if (c != 0) return c;

        c = offA.CompareTo(offB);
        if (c != 0) return c;

        c = gapA.CompareTo(gapB);
        if (c != 0) return c;

        c = countA.CompareTo(countB);
        if (c != 0) return c;

        return OverAll(packA, need, n).CompareTo(OverAll(packB, need, n));
    }

    /// <summary>每个槽位后缀里各目标技能最多还能补多少级（乐观上界，用于剪枝）。</summary>
    static int[][] BuildSuffixGain(int[] levels, GoalCtx gctx, int n)
    {
        var suffix = new int[levels.Length + 1][];
        for (int i = 0; i <= levels.Length; i++) suffix[i] = new int[n];
        for (int i = levels.Length - 1; i >= 0; i--)
        {
            for (int g = 0; g < n; g++)
            {
                suffix[i][g] = suffix[i + 1][g];
                if (gctx.IsSetBonus[g] || gctx.Goals[g].Tier == GoalTier.Bonus) continue;
                suffix[i][g] += gctx.SlotGain[g][Math.Clamp(levels[i], 1, 4)];
            }
        }
        return suffix;
    }

    static void ConsiderFill(int[] levels, int[] rem, int[] pack, List<(int, DecoOpt)> acc,
                             int[] need, GoalCtx gctx, int n, FillResult best)
    {
        int off = SumOffGoal(acc);
        int gap = SlotGapOf(levels, acc);
        if (CompareFill(rem, pack, off, acc.Count, gap,
                        best.Rem, best.Pack, best.Off, best.Acc.Count, best.SlotGap,
                        need, gctx, gctx.Weight, n) >= 0) return;
        best.Acc = new List<(int, DecoOpt)>(acc);
        best.Pack = (int[])pack.Clone();
        best.Rem = (int[])rem.Clone();
        best.Off = off;
        best.SlotGap = gap;
    }

    /// <summary>DFS 候选排序：和贪心同一套评级，覆盖高 → 少带目标外词条 → 少溢出 → 槽位贴合。</summary>
    static int CompareFillChoice(DecoOpt a, DecoOpt b, int[] rem, int n, int[] weight, int slotLevel)
    {
        int c = DecoRank.Compare(RankOf(a, rem, n, weight, slotLevel),
                                 RankOf(b, rem, n, weight, slotLevel));
        if (c != 0) return c;
        return string.CompareOrdinal(a.Name, b.Name);
    }

    /// <summary>
    /// 带剪枝的插珠搜索：按槽位等级升序逐槽决定插哪颗/留空。
    /// 与旧 Allocate 的区别是「找到第一个满足解就停」改成「在预算内找综合代价最小的解」，
    /// 所以会把「看破 Lv8」这种多出来的等级、以及带整备/治愈的无关词条压掉。
    /// </summary>
    static void SearchFill(int[] levels, int[] rem, int[] need, int[] pack, int[] qtyLeft,
                           List<DecoOpt> decos, int[][] bySlot, List<(int, DecoOpt)> acc,
                           int si, GoalCtx gctx, int[] weight, int[][] suffixGain,
                           ref int nodes, int nodeLimit, FillResult best)
    {
        if (nodes >= nodeLimit) return;
        nodes++;
        int n = gctx.N;

        bool allMet = true;
        for (int g = 0; g < n; g++) if (rem[g] > 0) { allMet = false; break; }
        if (allMet || si >= levels.Length)
        {
            ConsiderFill(levels, rem, pack, acc, need, gctx, n, best);
            return;
        }

        // 乐观上界剪枝：剩余槽位全按每孔最高级补。只有「每一项都不可能比 best 更好、
        // 且至少一项严格更差」时才剪 —— 同档总收益口径下不能拿单个目标的缺口直接判死。
        bool anyBetter = false, anyStrictWorse = false;
        for (int g = 0; g < n; g++)
        {
            if (gctx.IsSetBonus[g] || gctx.Goals[g].Tier == GoalTier.Bonus) continue;
            int optimistic = rem[g] - suffixGain[si][g];
            if (optimistic < 0) optimistic = 0;
            if (optimistic < best.Rem[g]) { anyBetter = true; break; }
            if (optimistic > best.Rem[g]) anyStrictWorse = true;
        }
        if (!anyBetter && anyStrictWorse) return;

        int L = Math.Clamp(levels[si], 1, 4);
        uint needMask = 0;
        for (int g = 0; g < n; g++) if (rem[g] > 0) needMask |= 1u << g;

        var cand = new List<int>(16);
        var idxs = bySlot[L];
        for (int k = 0; k < idxs.Length; k++)
        {
            int i = idxs[k];
            if (qtyLeft[i] <= 0) continue;
            var d = decos[i];
            if ((d.Mask & needMask) == 0) continue;
            cand.Add(i);
        }

        cand.Sort((a, b) => CompareFillChoice(decos[a], decos[b], rem, n, weight, L));

        // 单槽只展开评分最好的前 14 颗，避免「几十颗带无关词条的双词条珠」把预算耗光；
        // 同一个 (词条向量, OffGoal) 的重复珠子在排序里相邻，真正需要的样例会排在前面。
        int take = Math.Min(cand.Count, 14);
        for (int ci = 0; ci < take; ci++)
        {
            if (nodes >= nodeLimit) return;
            int i = cand[ci];
            var d = decos[i];

            var savedRem = new int[n];
            var savedPack = new int[n];
            bool touched = false;
            for (int g = 0; g < n; g++)
            {
                int gain = Lv(d.G, g);
                if (gain <= 0) continue;
                touched = true;
                savedRem[g] = rem[g];
                savedPack[g] = pack[g];
                int use = Math.Min(rem[g], gain);
                rem[g] -= use;
                pack[g] += gain;
            }
            if (!touched) continue;

            qtyLeft[i]--;
            acc.Add((si, d));
            SearchFill(levels, rem, need, pack, qtyLeft, decos, bySlot, acc,
                       si + 1, gctx, weight, suffixGain, ref nodes, nodeLimit, best);
            acc.RemoveAt(acc.Count - 1);
            qtyLeft[i]++;

            for (int g = 0; g < n; g++)
            {
                if (Lv(d.G, g) <= 0) continue;
                rem[g] = savedRem[g];
                pack[g] = savedPack[g];
            }
        }

        // 这个槽空着，继续下一个（只有剩余槽位真的可能更优时递归里也会被剪掉）
        SearchFill(levels, rem, need, pack, qtyLeft, decos, bySlot, acc,
                   si + 1, gctx, weight, suffixGain, ref nodes, nodeLimit, best);
    }

    /// <summary>
    /// 从第 from 个槽开始，这些槽位总共最多能补多少级技能 g：
    /// 每个槽按「一个 L 级孔最多补几级」（slotGain[g][L]）累加，再被库存等级封顶。
    /// 4 级孔能插 +2/+3/+4 珠，所以不能拿「槽数」当补级上界。
    /// </summary>
    static int SlotCapacity(int[] levels, int from, int g, int[][] slotGain, int stock)
    {
        int cap = 0;
        for (int i = from; i < levels.Length; i++)
            cap += slotGain[g][Math.Clamp(levels[i], 1, 4)];
        return Math.Min(cap, stock);
    }

    /// <summary>
    /// 把珠子填进槽位。槽位按等级升序；每个槽先试「正好这个槽等级」的珠子（不浪费），
    /// 再试低等级需求的珠子。找不到就跳过该槽（留空，最后在结果里说明）。
    /// </summary>
    static bool Allocate(int[] levels, int[] need, List<DecoOpt> decos, int[][] bySlot, int[] qtyLeft,
                         int si, List<(int, DecoOpt)> acc, int[] accPack, int n,
                         int[][] slotGain, int[] skillStock, int[] weight, int maxPerDeco, ref int nodes,
                         int nodeLimit = 8_000)
    {
        if (++nodes > nodeLimit) return AllNeededMet(need, n);
        if (AllNeededMet(need, n)) return true;
        if (si >= levels.Length) return false;

        int slotsLeft = levels.Length - si;
        int needTotal = 0;
        for (int g = 0; g < n; g++) needTotal += need[g];
        // 一个槽最多插一颗珠，一颗珠最多补「单珠最高等级和」那么多级（植学珠4 那种是 4 级）
        if (needTotal > slotsLeft * maxPerDeco) return false;

        int L = levels[si];

        // 候选：等级够用、还有库存、能减少缺口
        var tried = new List<int>(16);
        // 同 (词条向量, 槽需求) 的珠子只试一颗。(G << 4) 在 16 项目标时会溢出丢掉最高位技能，改用元组
        var keys = new HashSet<(long G, int Slot)>();

        var idxs = bySlot[Math.Clamp(L, 1, 4)];
        for (int k = 0; k < idxs.Length; k++)
        {
            int i = idxs[k];
            var d = decos[i];
            if (qtyLeft[i] <= 0) continue;
            if (RankOf(d, need, n, weight, L).Empty) continue;

            // 同 (槽需求, 词条向量) 的珠子只试一颗，避免重复分支
            if (!keys.Add((d.G, d.Slot))) continue;
            tried.Add(i);
        }

        // 评级高的先试（补齐 → 少带目标外词条 → 少溢出 → 槽位贴合）
        tried.Sort((a, b) =>
        {
            int c = DecoRank.Compare(RankOf(decos[a], need, n, weight, L),
                                     RankOf(decos[b], need, n, weight, L));
            if (c != 0) return c;
            return string.CompareOrdinal(decos[a].Name, decos[b].Name);
        });

        foreach (int i in tried)
        {
            var d = decos[i];

            int[] savedNeed = new int[n];
            int[] savedPack = new int[n];
            for (int g = 0; g < n; g++)
            {
                int gain = Lv(d.G, g);
                if (gain == 0) continue;
                int use = Math.Min(need[g], gain);
                savedNeed[g] = use;
                savedPack[g] = gain;          // 珠子在游戏里就是加这么多级，如实累计
                need[g] -= use;
                accPack[g] += gain;
            }

            qtyLeft[i]--;
            acc.Add((si, d));

            if (Allocate(levels, need, decos, bySlot, qtyLeft, si + 1, acc, accPack, n,
                         slotGain, skillStock, weight, maxPerDeco, ref nodes)) return true;

            acc.RemoveAt(acc.Count - 1);
            qtyLeft[i]++;
            for (int g = 0; g < n; g++) { need[g] += savedNeed[g]; accPack[g] -= savedPack[g]; }
        }

        // 这个槽空着，继续下一个
        return Allocate(levels, need, decos, bySlot, qtyLeft, si + 1, acc, accPack, n,
                        slotGain, skillStock, weight, maxPerDeco, ref nodes);
    }

    /// <summary>
    /// 逐项比「还剩多少缺口」：前面的目标压倒后面（goals 已按档位 + 优先级排好）。
    /// 返回负 = a 补得更好。
    /// </summary>
    static int CompareShortfall(int[] a, int[] b, int n)
    {
        for (int g = 0; g < n; g++)
        {
            int c = a[g].CompareTo(b[g]);
            if (c != 0) return c;
        }
        return 0;
    }

    /// <summary>
    /// 珠子插下去浪费掉的等级：目标词条溢出（补过头）+ 目标外词条（压根用不上）。
    /// 孔位是稀缺资源，浪费越少越好 —— 同分时用它决定用哪套插法。
    /// </summary>
    static int DecoWasteOf(List<(int, DecoOpt)> acc, int[] pack, int[] need, int n)
    {
        int w = 0;
        for (int g = 0; g < n; g++) w += Math.Max(0, pack[g] - need[g]);
        foreach (var (_, d) in acc) w += d.OffGoal;
        return w;
    }

    static bool AllNeededMet(int[] need, int n)
    {
        for (int g = 0; g < n; g++) if (need[g] > 0) return false;
        return true;
    }
}
