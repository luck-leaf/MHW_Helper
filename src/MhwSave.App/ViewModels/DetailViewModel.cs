using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;
using MhwSave.App;
using MhwSave.Core;

namespace MhwSave.App.ViewModels;

/// <summary>详情面板顶部的一枚属性徽章（稀有度 / 攻击 / 槽位 …）。</summary>
public sealed class DetailChip
{
    public string Label { get; init; } = "";
    public string Value { get; init; } = "";
    /// <summary>数值前面的小图标（例如槽位对应的 1~4 级镶嵌孔），没有就为空。</summary>
    public IReadOnlyList<BitmapSource> Icons { get; init; } = Array.Empty<BitmapSource>();
    public bool HasIcons => Icons.Count > 0;
}

/// <summary>
/// 详情面板里的一行。三种形态：
/// ① 纯文本（Main + 可选 Sub）；② 右侧带数值（Main + Value）；③ 可点击跳转（LinkKind + LinkKey 非空）。
/// </summary>
public sealed class DetailLine
{
    public string Main { get; init; } = "";
    public string Sub { get; init; } = "";
    public string Value { get; init; } = "";

    /// <summary>跳转目标类型：item / weapon / armor / set / charm / deco / skill / monster / location / layered。</summary>
    public string LinkKind { get; init; } = "";
    public string LinkKey { get; init; } = "";

    public bool IsLink => LinkKind.Length > 0 && LinkKey.Length > 0;
    public bool HasSub => Sub.Length > 0;
    public bool HasValue => Value.Length > 0;

    private BitmapSource? _icon;
    private bool _iconLoaded;
    /// <summary>可跳转行前面的物品小图标（素材/武器/防具/护石/珠子）；查不到为 null。</summary>
    public BitmapSource? Icon
    {
        get
        {
            if (!_iconLoaded)
            {
                _iconLoaded = true;
                string? cat = LinkKind switch
                {
                    "item" => "items",
                    "weapon" => "weapons",
                    "armor" => "armors",
                    "charm" => "charms",
                    "deco" => "decos",
                    _ => null,
                };
                if (cat != null) _icon = IconProvider.Get(cat, LinkKey);
                else if (LinkKind == "skill") _icon = IconProvider.SkillIconOrBonus(LinkKey);
            }
            return _icon;
        }
    }
    public bool HasIcon => Icon != null;
}

/// <summary>详情面板里的一个分组（「采集点」「用于制作 · 武器」…）。</summary>
public sealed class DetailSection
{
    public string Title { get; init; } = "";
    public string Hint { get; init; } = "";
    public List<DetailLine> Lines { get; init; } = new();

    public bool HasHint => Hint.Length > 0;
    public bool HasLines => Lines.Count > 0;
}

/// <summary>
/// 右侧详情面板。数据库页任意一行点开都走这里，把不同表的数据投影成同一套
/// 「徽章 + 说明 + 分组列表」，并在分组里给出可点击的交叉引用
/// （素材 ⇄ 装备 ⇄ 套装 ⇄ 怪物／地区）。
/// </summary>
public sealed class DetailViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<DetailChip> Chips { get; } = new();
    public ObservableCollection<DetailSection> Sections { get; } = new();

    private bool _isOpen;
    public bool IsOpen { get => _isOpen; private set => Set(ref _isOpen, value); }

    private string _title = "";
    public string Title { get => _title; private set => Set(ref _title, value); }

    private string _kindText = "";
    public string KindText { get => _kindText; private set => Set(ref _kindText, value); }

    private string _rarityText = "";
    public string RarityText { get => _rarityText; private set { Set(ref _rarityText, value); OnPropertyChanged(nameof(HasRarity)); } }
    public bool HasRarity => RarityText.Length > 0;

    private string _desc = "";
    public string Desc { get => _desc; private set { Set(ref _desc, value); OnPropertyChanged(nameof(HasDesc)); } }
    public bool HasDesc => Desc.Length > 0;

    private string _footer = "";
    public string Footer { get => _footer; private set { Set(ref _footer, value); OnPropertyChanged(nameof(HasFooter)); } }
    public bool HasFooter => Footer.Length > 0;

    public bool HasChips => Chips.Count > 0;
    public bool HasSections => Sections.Count > 0;

    private BitmapSource? _icon;
    /// <summary>标题旁边的物品图标（查不到为 null，界面不显示）。</summary>
    public BitmapSource? Icon { get => _icon; private set { _icon = value; OnPropertyChanged(nameof(Icon)); OnPropertyChanged(nameof(HasIcon)); } }
    public bool HasIcon => Icon != null;

    public void Close()
    {
        IsOpen = false;
        Opened?.Invoke(false);
    }

    /// <summary>面板开合回调（MainWindow 用它跑滑入/滑出动画）。</summary>
    public Action<bool>? Opened;

    /// <summary>打开后要滚动到顶部。</summary>
    public Action? ScrollTop;

    private void Begin(string title, string kindText, string rarity, string desc, string footer)
    {
        Title = title;
        KindText = kindText;
        RarityText = rarity;
        Desc = desc;
        Footer = footer;
        Icon = null;
        Chips.Clear();
        Sections.Clear();
        IsOpen = true;
        Opened?.Invoke(true);
        ScrollTop?.Invoke();
    }

    private void End()
    {
        OnPropertyChanged(nameof(HasChips));
        OnPropertyChanged(nameof(HasSections));
    }

    private void AddSection(string title, IEnumerable<DetailLine> lines, string hint = "")
    {
        var list = lines.ToList();
        if (list.Count == 0) return;
        Sections.Add(new DetailSection { Title = title, Hint = hint, Lines = list });
    }

    // ═════════ 各类条目 ═════════

    /// <summary>素材（kiranico 道具页的等价物）。</summary>
    public void OpenItem(ItemDto item)
    {
        Begin(item.Name, "素材", item.RarityText, item.Desc,
            "");
        Icon = IconProvider.Get("items", item.Name);
        Chips.Add(new DetailChip { Label = "稀有度", Value = item.RarityText });
        Chips.Add(new DetailChip { Label = "最大", Value = item.MaxText });
        Chips.Add(new DetailChip { Label = "购买", Value = item.BuyText });
        Chips.Add(new DetailChip { Label = "出售", Value = item.SellText });

        AddSection("采集点",
            item.GatherGroups.Select(g => new DetailLine
            {
                Main = g.Title,
                Sub = g.ModeText,
                Value = g.RateText,
            }),
            item.GatherCount == 0 ? "" : $"{item.GatherGroups.Count} 处 · 最高 {item.GatherGroups.Max(g => g.BestRate)}%");

        AddSection("怪物调查报酬",
            item.MonsterGroups.Select(g => new DetailLine
            {
                Main = g.Title,
                Sub = MonsterModeText(g),
                Value = g.RateText.Replace(" · ", " · ", StringComparison.Ordinal),
            }),
            item.MonsterGroups.Count == 0 ? "" : $"{item.MonsterGroups.Count} 只");

        AddSection("任务报酬",
            item.QuestGroups.Select(g => new DetailLine
            {
                Main = g.Name,
                Sub = "",
                Value = g.RateText,
            }),
            item.QuestGroups.Count == 0 ? "" : $"{item.QuestGroups.Count} 个任务");

        AddSection("随从探险队",
            item.TailGroups.Select(g => new DetailLine
            {
                Main = g.Title,
                Sub = g.Rows.Select(r => r.Mode == "随从探险队" ? "" : r.Mode).FirstOrDefault(m => m.Length > 0) ?? "",
                Value = g.RateText,
            }),
            item.TailGroups.Count == 0 ? "" : $"{item.TailGroups.Count} 处");

        AddSection("用于制作 · 武器",
            item.WeaponUses.Select(u => new DetailLine
            {
                Main = u.Name,
                LinkKind = "weapon",
                LinkKey = u.Name,
                Value = u.Count > 1 ? $"×{u.Count}" : "×1",
            }),
            item.WeaponUseCount == 0 ? "" : $"{item.WeaponUseCount} 件");

        AddSection("用于制作 · 防具",
            item.ArmorUses.Select(u => new DetailLine
            {
                Main = u.Name,
                LinkKind = "armor",
                LinkKey = u.Name,
                Value = u.Count > 1 ? $"×{u.Count}" : "×1",
            }),
            item.ArmorUseCount == 0 ? "" : $"{item.ArmorUseCount} 件");

        AddSection("用于制作 · 护石",
            item.CharmUses.Select(u => new DetailLine
            {
                Main = u.Name,
                LinkKind = "charm",
                LinkKey = u.Name,
                Value = u.Count > 1 ? $"×{u.Count}" : "×1",
            }),
            item.CharmUseCount == 0 ? "" : $"{item.CharmUseCount} 件");

        if (!HasSections)
        {
            AddSection("说明", new[] { new DetailLine { Main = "这件素材没有登记获取途径与用途。" } });
        }
        End();
    }

    /// <summary>kiranico 的报酬档位英文转中文，避免详情页出现 Investigation Reward (Silver)。</summary>
    private static string MonsterModeText(ItemDropGroup g)
    {
        var parts = new List<string>();
        foreach (var r in g.Rows.OrderBy(r => r.Mode))
        {
            string label = r.Mode switch
            {
                "Investigation Reward (Bronze)" => "调查·铜",
                "Investigation Reward (Silver)" => "调查·银",
                "Investigation Reward (Gold)" => "调查·金",
                _ => r.Mode,
            };
            if (label.Length > 0) parts.Add($"{label} {r.Rate}%");
        }
        return parts.Count == 0 ? "" : string.Join(" · ", parts);
    }

    public void OpenWeapon(WeaponDto w)
    {
        Begin(w.Name, "武器", w.RarityText, w.Note ?? "",
            "");
        Icon = IconProvider.Get("weapons", w.Name);
        Chips.Add(new DetailChip { Label = "种类", Value = w.TypeCn });
        Chips.Add(new DetailChip { Label = "攻击", Value = w.Attack.ToString() });
        if (w.ElementValue > 0 || !string.IsNullOrEmpty(w.Element))
            Chips.Add(new DetailChip { Label = "属性", Value = w.ElementText });
        Chips.Add(new DetailChip { Label = "会心", Value = w.Affinity == 0 ? "0%" : $"{w.Affinity}%" });
        if (w.Defense > 0) Chips.Add(new DetailChip { Label = "防御", Value = w.Defense.ToString() });
        Chips.Add(new DetailChip { Label = "槽位", Value = w.SlotText });
        if (w.Cost > 0) Chips.Add(new DetailChip { Label = "费用", Value = w.CostText });

        var craft = new List<DetailLine>();
        if (w.Predecessor.Length > 0)
        {
            craft.Add(new DetailLine { Main = "由前置武器强化", Sub = $"「{w.Predecessor}」", LinkKind = "weapon", LinkKey = w.Predecessor });
        }
        else
        {
            craft.Add(new DetailLine { Main = w.Craftable ? "可直接制作" : "不可制作（鉴定／活动获得）" });
        }
        if (w.Unlock.Length > 0) craft.Add(new DetailLine { Main = "解锁", Sub = w.Unlock });
        AddSection("制作条件", craft);

        var mats = w.Materials.Count > 0 ? w.Materials : w.UpgradeMaterials;
        string label = w.Materials.Count > 0 ? "制作材料" : "强化材料（上一级武器所需）";
        AddSection(label,
            MaterialLines(mats),
            mats.Count == 0 ? "" : $"{mats.Count} 种");
        End();
    }

    /// <summary>材料清单 → 可点击的素材行（在素材库里找不到的退化成纯文本）。</summary>
    private static IEnumerable<DetailLine> MaterialLines(IEnumerable<MaterialDto> mats)
    {
        var db = MhwDatabase.Current;
        foreach (var m in mats)
        {
            var item = db.FindItem(m.Name);
            yield return new DetailLine
            {
                Main = m.Name,
                LinkKind = item != null ? "item" : "",
                LinkKey = item?.Name ?? "",
                Value = m.Qty > 1 ? $"×{m.Qty}" : "×1",
            };
        }
    }

    /// <summary>
    /// 解锁条件行：只看「讨伐过 / 拿到过 / 素材齐全」这类玩家能听懂的条件。
    /// 「剧情标记 N」是存档 flag，玩家看不懂编号，只在表格列的悬停提示里留作追溯。
    /// </summary>
    static List<DetailLine> UnlockLines(List<string> conds)
    {
        var real = conds.Where(c => !c.StartsWith("剧情标记", StringComparison.Ordinal)).ToList();
        if (real.Count > 0) return real.Select(c => new DetailLine { Main = c }).ToList();
        return new List<DetailLine>
        {
            new() { Main = "素材齐备即可制作", Sub = "游戏里没有额外的解锁开关" },
        };
    }

    static string UnlockHint(List<string> conds)
    {
        int real = conds.Count(c => !c.StartsWith("剧情标记", StringComparison.Ordinal));
        return real > 1 ? $"{real} 条（同时满足）" : "";
    }
    /// <summary>套装技能的每一档：件数 + 效果名 + 效果等级（setbonus.desc 里的 LvN 是件数，不是等级）。</summary>
    private static string BonusRanks(string desc, IEnumerable<(int Pieces, int Level)> ranks)
    {
        var names = new Dictionary<int, string>();
        foreach (var seg in (desc ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var m = System.Text.RegularExpressions.Regex.Match(seg, @"Lv(\d+)\s*([^\s，,（(]+)");
            if (!m.Success) continue;
            int pcs = int.Parse(m.Groups[1].Value);
            if (!names.ContainsKey(pcs)) names[pcs] = m.Groups[2].Value;
        }
        return string.Join(" / ", ranks.Select(r =>
            names.TryGetValue(r.Pieces, out var n) ? $"{r.Pieces}件 {n} Lv{r.Level}" : $"{r.Pieces}件 Lv{r.Level}"));
    }
    /// <summary>套装效果 desc 的每一段：件数 / 效果名 / 中文说明（desc 里的 LvN 是件数）。</summary>
    private static (int Pieces, string Name, string Text)? BonusSegOne(string desc, int pieces)
    {
        foreach (var seg in (desc ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var m = System.Text.RegularExpressions.Regex.Match(seg.Trim(), @"^Lv(\d+)\s*(\S+)\s*(.*)$");
            if (!m.Success) continue;
            if (int.Parse(m.Groups[1].Value) != pieces) continue;
            return (pieces, m.Groups[2].Value, m.Groups[3].Value.Trim());
        }
        return null;
    }
    private static string BonusTierName(string desc, int pieces) => BonusSegOne(desc, pieces)?.Name ?? "";
    private static string BonusTierText(string desc, int pieces) => BonusSegOne(desc, pieces)?.Text ?? "";

    public void OpenArmorPiece(ArmorPieceDto p)
    {
        Begin(p.Name, "防具", p.RarityText, p.Desc,
            "");
        Icon = IconProvider.Get("armors", p.Name);
        Chips.Add(new DetailChip { Label = "部位", Value = p.PartCn });
        Chips.Add(new DetailChip { Label = "防御", Value = p.Defense.ToString() });
        if (p.DefenseMax > 0) Chips.Add(new DetailChip { Label = "强化上限", Value = p.DefenseMax.ToString() });
        Chips.Add(new DetailChip
        {
            Label = "槽位",
            Value = p.SlotText,
            Icons = p.Slots.Where(l => l >= 1).Select(l => IconProvider.SlotIcon(l))
                .Where(b => b != null).Select(b => b!).ToList(),
        });
        Chips.Add(new DetailChip { Label = "耐性", Value =
            $"火{p.Res.Fire} 水{p.Res.Water} 雷{p.Res.Thunder} 冰{p.Res.Ice} 龙{p.Res.Dragon}" });

        AddSection("自带技能",
            p.Skills.Select(s => new DetailLine
            {
                Main = s.Name,
                LinkKind = "skill",
                LinkKey = s.Name,
                Value = $"Lv{s.Level}",
            }),
            p.Skills.Count == 0 ? "" : $"{p.Skills.Count} 条 · 合计 {p.SkillLevelSum} 级");

        if (p.BonusName.Length > 0)
        {
            var bonus = MhwDatabase.Current.SetBonuses.TryGetValue(p.BonusSlug, out var b) ? b : null;
            AddSection("套装技能", new[]
            {
                new DetailLine
                {
                    Main = p.BonusName,
                    Sub = bonus == null ? "" : BonusRanks(bonus.Desc, bonus.Ranks.Select(r => (r.Pieces, r.Level))),
                    LinkKind = "skill",
                    // 用 slug 跳转，避免同名系列技能（如两种「风漂龙之恩宠」）点错条目
                    LinkKey = bonus?.Slug ?? p.BonusName,
                },
            });
        }

        if (p.SetName.Length > 0)
        {
            AddSection("所属套装", new[]
            {
                new DetailLine
                {
                    Main = p.SetName,
                    Sub = p.Alias.Length > 0 ? $"旧译名：{p.Alias}" : "",
                    LinkKind = "set",
                    LinkKey = p.SetName,
                },
            });
        }

        AddSection("制作材料", MaterialLines(p.Materials), p.Materials.Count == 0 ? "" : $"{p.Materials.Count} 种");
        AddSection("解锁条件", UnlockLines(p.UnlockConds), UnlockHint(p.UnlockConds));
        End();
    }

    public void OpenArmorSet(ArmorSetDto s)
    {
        var db = MhwDatabase.Current;
        Begin(s.Name, "防具套装", s.RarityText, "",
            "");
        Icon = IconProvider.Get("sets", s.Name);
        Chips.Add(new DetailChip { Label = "件数", Value = s.PieceCount.ToString() });
        Chips.Add(new DetailChip { Label = "防御合计", Value = s.DefenseText });
        Chips.Add(new DetailChip { Label = "技能合计", Value = $"{s.SkillLevelSum} 级" });

        AddSection("部件",
            s.Pieces.Select(p => new DetailLine
            {
                Main = p.Name,
                Sub = $"{p.PartCn} · {p.SkillText}",
                LinkKind = "armor",
                LinkKey = p.Name,
                Value = $"防 {p.Defense}",
            }),
            $"{s.PieceCount} 件");

        if (db.SetBonusBySetId.TryGetValue(s.Id, out var slug) && db.SetBonuses.TryGetValue(slug, out var bonus))
        {
            AddSection("套装技能",
                new[] { new DetailLine
                    {
                        Main = bonus.Name,
                        Sub = "",
                        LinkKind = "skill",
                        LinkKey = bonus.Slug,
                    } }
                    .Concat(bonus.Ranks.Select(r => new DetailLine
                    {
                        Main = BonusTierName(bonus.Desc, r.Pieces) is { Length: > 0 } tierName
                            ? $"{r.Pieces} 件 · {tierName} Lv{r.Level}"
                            : $"{r.Pieces} 件 · Lv{r.Level}",
                        Sub = BonusTierText(bonus.Desc, r.Pieces),
                    })),
                bonus.RankText);
        }

        var skillGroups = s.Pieces.SelectMany(p => p.Skills)
            .GroupBy(x => x.Name)
            .Where(g => g.Sum(x => x.Level) > 0)
            .OrderByDescending(g => g.Sum(x => x.Level));
        AddSection("技能合计",
            skillGroups.Select(g => new DetailLine
            {
                Main = g.Key,
                LinkKind = "skill",
                LinkKey = g.Key,
                Value = $"合计 {g.Sum(x => x.Level)} 级 · {g.Count()} 件",
            }));

        var mats = s.Pieces.SelectMany(p => p.Materials)
            .GroupBy(m => m.Name)
            .Select(g => new MaterialDto { Name = g.Key, Qty = g.Sum(x => x.Qty) })
            .OrderByDescending(m => m.Qty).ToList();
        AddSection("制作材料（五件合计）", MaterialLines(mats), $"{mats.Count} 种");
        AddSection("解锁条件", UnlockLines(s.UnlockConds), UnlockHint(s.UnlockConds));
        End();
    }

    public void OpenCharm(CharmDto c)
    {
        Begin(c.Name, "护石", c.RarityText, "",
            "");
        Icon = IconProvider.Get("charms", c.Name);
        Chips.Add(new DetailChip { Label = "稀有度", Value = c.RarityText });
        Chips.Add(new DetailChip { Label = "技能数", Value = c.SkillCount.ToString() });
        Chips.Add(new DetailChip { Label = "等级合计", Value = c.SkillLevelSum.ToString() });

        AddSection("技能",
            c.Skills.Select(s => new DetailLine
            {
                Main = s.Name,
                LinkKind = "skill",
                LinkKey = s.Name,
                Value = $"Lv{s.Level}",
            }));

        var craft = new List<DetailLine>();
        if (c.Predecessor.Length > 0)
            craft.Add(new DetailLine { Main = "由上一级护石强化", Sub = $"「{c.Predecessor}」", LinkKind = "charm", LinkKey = c.Predecessor });
        else
            craft.Add(new DetailLine { Main = c.Craftable ? "可直接制作" : "不可制作" });
        if (c.UnlockMaterials.Count > 0)
            craft.Add(new DetailLine { Main = "需要先解锁素材", Sub = string.Join("、", c.UnlockMaterials) });
        AddSection("制作条件", craft);

        AddSection("制作材料", MaterialLines(c.Materials), c.Materials.Count == 0 ? "" : $"{c.Materials.Count} 种");
        End();
    }

    public void OpenDeco(DecorationCatalog.DecoInfo d)
    {
        Begin(d.NameCn, "珠子", d.Rarity == 0 ? "" : $"R{d.Rarity}", "",
            "");
        Icon = IconProvider.Get("decos", d.NameCn);
        Chips.Add(new DetailChip { Label = "孔位", Value = d.Slot == 0 ? "—" : $"【{d.Slot}】" });
        Chips.Add(new DetailChip { Label = "稀有度", Value = d.Rarity == 0 ? "—" : $"R{d.Rarity}" });
        if (d.NameEn.Length > 0) Chips.Add(new DetailChip { Label = "英文名", Value = d.NameEn });

        AddSection("提供词条",
            d.Skills.Select(s => new DetailLine
            {
                Main = s.Name,
                LinkKind = "skill",
                LinkKey = s.Name,
                Value = $"Lv{s.Level}",
            }));
        End();
    }

    public void OpenSkill(SkillDto s)
    {
        var db = MhwDatabase.Current;
        Begin(s.Name, s.IsSeries ? "套装词条" : "词条", s.LevelText, s.Desc, "");
        Chips.Add(new DetailChip { Label = "上限", Value = s.LevelText });
        Chips.Add(new DetailChip { Label = "类型", Value = s.IsSeries ? "系列（按件数触发）" : "常规" });
        Chips.Add(new DetailChip { Label = "分级", Value = s.Ranks.Count.ToString() });

        IEnumerable<DetailLine> rankLines;
        if (s.IsSeries)
        {
            SetBonusDto? bonus = null;
            if (!string.IsNullOrEmpty(s.Slug)) db.SetBonuses.TryGetValue(s.Slug, out bonus);
            if (bonus == null) db.SetBonusByName.TryGetValue(s.Name, out bonus);
            rankLines = bonus != null && bonus.Ranks.Count > 0
                ? bonus.Ranks.OrderBy(r => r.Level).ThenBy(r => r.Pieces).Select(r => new DetailLine
                {
                    Main = $"{r.Pieces} 件 · Lv{r.Level}",
                    Sub = s.Ranks.FirstOrDefault(x => x.Pieces == r.Pieces)?.Text ?? bonus.EffectTextOf(r),
                })
                : s.Ranks.Select(r => new DetailLine { Main = $"{r.Pieces} 件", Sub = r.Text });
        }
        else
        {
            rankLines = s.Ranks.Select(r => new DetailLine { Main = $"Lv{r.Level}", Sub = r.Text });
        }

        AddSection(s.IsSeries ? "按装备件数生效" : "每一级效果", rankLines);

        // 反查：哪些防具单件带这条词条（最多列 12 件，避免面板被长列表淹没）
        var pieces = db.AllArmorPieces.Where(p => p.Skills.Any(x => x.Name == s.Name))
            .OrderByDescending(p => p.Rarity).ThenBy(p => p.Name).ToList();
        AddSection("带此词条的防具",
            pieces.Take(12).Select(p => new DetailLine
            {
                Main = p.Name,
                Sub = $"{p.RarityText} · {p.PartCn} · Lv{p.Skills.First(x => x.Name == s.Name).Level}",
                LinkKind = "armor",
                LinkKey = p.Name,
            }),
            pieces.Count == 0 ? "" : pieces.Count > 12 ? $"{pieces.Count} 件（显示前 12）" : $"{pieces.Count} 件");

        var charms = db.Charms.Where(c => c.Skills.Any(x => x.Name == s.Name)).ToList();
        AddSection("带此词条的护石",
            charms.Take(8).Select(c => new DetailLine
            {
                Main = c.Name,
                Sub = $"{c.RarityText} · Lv{c.Skills.First(x => x.Name == s.Name).Level}",
                LinkKind = "charm",
                LinkKey = c.Name,
            }),
            charms.Count == 0 ? "" : charms.Count > 8 ? $"{charms.Count} 件（显示前 8）" : $"{charms.Count} 件");
        End();
    }

    public void OpenMonster(MonsterDto m)
    {
        Begin(m.Name, m.SizeText == "大型" ? "大型怪物" : (m.SizeText == "小型" ? "小型怪物" : "怪物"),
            m.DangerText == "—" ? "" : $"危险度 {m.DangerText}", m.Notes,
            "");
        Chips.Add(new DetailChip { Label = "危险度", Value = m.DangerText });
        Chips.Add(new DetailChip { Label = "最大血量", Value = m.MaxHp > 0 ? m.MaxHp.ToString("N0") : "—" });
        Chips.Add(new DetailChip { Label = "弱点", Value = m.WeakText });
        if (m.CaptureRate.Length > 0) Chips.Add(new DetailChip { Label = "捕获率", Value = m.CaptureRate });

        AddSection("血量分级",
            m.Ranks.Select(r => new DetailLine { Main = r.Label, Value = r.Hp.ToString("N0") }),
            m.Ranks.Count == 0 && m.BaseHp.Length > 0 ? "" : "");

        if (m.BaseHp.Length > 0 && m.Ranks.Count == 0)
            AddSection("血量", new[] { new DetailLine { Main = "基础血量", Value = m.BaseHp } });

        var res = new List<DetailLine>();
        foreach (var (key, cn) in new[]
                 {
                     ("fire", "火"), ("water", "水"), ("thunder", "雷"), ("ice", "冰"), ("dragon", "龙"),
                     ("poison", "毒"), ("paralysis", "麻痹"), ("sleep", "睡眠"), ("blast", "爆破"), ("stun", "昏厥"),
                 })
        {
            if (!m.Res.TryGetValue(key, out int star)) continue;
            res.Add(new DetailLine { Main = cn, Value = $"{star}★" });
        }
        AddSection("属性耐性（★越多越弱）", res);

        AddSection("可破坏部位",
            m.Parts.Select(p => new DetailLine { Main = p }),
            m.PartCount == 0 ? "" : $"{m.PartCount} 个");

        AddSection("栖息地",
            m.Habitats.Select(h => new DetailLine
            {
                Main = h.Name,
                LinkKind = "location",
                LinkKey = h.Name,
            }),
            m.Habitats.Count == 0 ? "" : $"{m.Habitats.Count} 处");

        if (m.Tips.Length > 0)
            AddSection("要点", new[] { new DetailLine { Main = m.Tips } });
        End();
    }

    public void OpenLocation(LocationDto l)
    {
        Begin(l.Name, "地区", "", "", "");
        Chips.Add(new DetailChip { Label = "区域数", Value = l.Areas.ToString() });
        Chips.Add(new DetailChip { Label = "营地", Value = l.Camps.Count.ToString() });

        AddSection("营地",
            l.Camps.Select(c => new DetailLine { Main = c }));

        var monsters = MhwDatabase.Current.Monsters
            .Where(m => m.Habitats.Any(h => h.Name == l.Name))
            .OrderByDescending(m => m.DangerValue).ThenBy(m => m.Name).ToList();
        AddSection("出现怪物",
            monsters.Select(m => new DetailLine
            {
                Main = m.Name,
                Sub = m.DangerText == "—" ? m.SizeText : $"危险度 {m.DangerText} · {m.SizeText}",
                LinkKind = "monster",
                LinkKey = m.Name,
            }),
            monsters.Count == 0 ? "" : $"{monsters.Count} 种");

        // 这件地区能给到的素材（采集点里出现的素材）
        var items = MhwDatabase.Current.Items
            .Where(i => i.Drops.Any(d => d.Kind == "gather" && d.Name == l.Name))
            .OrderByDescending(i => i.Rarity).ToList();
        AddSection("此地区可采集的素材",
            items.Take(20).Select(i => new DetailLine
            {
                Main = i.Name,
                Sub = i.RarityText,
                LinkKind = "item",
                LinkKey = i.Name,
            }),
            items.Count == 0 ? "" : items.Count > 20 ? $"{items.Count} 种（显示前 20）" : $"{items.Count} 种");
        End();
    }

    public void OpenLayered(LayeredSetDto s)
    {
        Begin(s.Name, "外观套装", s.Rarity <= 0 ? "" : $"R{s.Rarity}", "",
            "");
        Chips.Add(new DetailChip { Label = "件数", Value = s.PieceCount.ToString() });

        foreach (var p in s.Pieces)
        {
            AddSection($"{p.Name}（{p.PartCn}）", MaterialLines(p.Materials), $"{p.Materials.Count} 种");
        }
        End();
    }

    // ═════════ 统一入口（详情面板内部跳转 + 启动参数）════════

    /// <summary>按类型 + 名称打开。找不到时不动（面板保持原样），返回 false。</summary>
    public bool Open(string kind, string key)
    {
        var db = MhwDatabase.Current;
        switch (kind)
        {
            case "item":
                if (db.FindItem(key) is { } it) { OpenItem(it); return true; }
                break;
            case "weapon":
                if (DbLookup.Weapon(key) is { } w) { OpenWeapon(w); return true; }
                break;
            case "armor":
                if (DbLookup.ArmorPiece(key) is { } ap) { OpenArmorPiece(ap); return true; }
                break;
            case "set":
                if (DbLookup.ArmorSet(key) is { } aset) { OpenArmorSet(aset); return true; }
                break;
            case "charm":
                if (DbLookup.Charm(key) is { } ch) { OpenCharm(ch); return true; }
                break;
            case "deco":
                if (DbLookup.Deco(key) is { } de) { OpenDeco(de); return true; }
                break;
            case "skill":
                if (DbLookup.Skill(key) is { } sk) { OpenSkill(sk); return true; }
                break;
            case "monster":
                if (DbLookup.Monster(key) is { } mo) { OpenMonster(mo); return true; }
                break;
            case "location":
                if (DbLookup.Location(key) is { } lo) { OpenLocation(lo); return true; }
                break;
            case "layered":
                if (DbLookup.Layered(key) is { } la) { OpenLayered(la); return true; }
                break;
        }

        // 找不到时也给反馈，避免点了没反应
        Begin(key, "未找到", "",
            $"百科里没有「{key}」（类别：{kind}）。可能是写法不同，试试别名、简称，或去掉【N】这类后缀。",
            "");
        End();
        return false;
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name);
    }

    private void OnPropertyChanged(string? name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>
/// 详情页交叉跳转用的名字索引。kiranico 的名字（「巨剑3」）和 poedb 的名字（「巨剑 III」）
/// 写法不完全一致，所以统一走「精确 → 去空格 → 前缀 → 包含」，命中即返回。
/// </summary>
internal static class DbLookup
{
    private static MhwDatabase Db => MhwDatabase.Current;

    public static WeaponDto? Weapon(string name) =>
        Match(Db.Weapons, name, x => x.Name, x => x.Slug);

    public static ArmorPieceDto? ArmorPiece(string name) =>
        Match(Db.AllArmorPieces, name, x => x.Name, x => x.Alias);

    public static ArmorSetDto? ArmorSet(string name) =>
        Match(Db.ArmorSets, name, x => x.Name, x => x.Slug);

    public static CharmDto? Charm(string name) =>
        Match(Db.Charms, name, x => x.Name, x => x.Slug);

    public static SkillDto? Skill(string name) =>
        Match(Db.Skills, name, x => x.Name, x => x.Slug);

    public static MonsterDto? Monster(string name) =>
        Match(Db.Monsters, name, x => x.Name, x => x.Slug);

    public static LocationDto? Location(string name) =>
        Match(Db.Locations, name, x => x.Name, x => x.Slug);

    public static LayeredSetDto? Layered(string name) =>
        Match(Db.Layered, name, x => x.Name, x => x.Slug);

    public static DecorationCatalog.DecoInfo? Deco(string key)
    {
        var all = Db.Decorations;
        foreach (var d in all)
            if (string.Equals(d.NameCn, key, StringComparison.Ordinal)) return d;
        foreach (var d in all)
            if (string.Equals(d.NameCn.Replace(" ", ""), key.Replace(" ", ""), StringComparison.Ordinal)) return d;
        if (int.TryParse(key, out int id))
        {
            foreach (var d in all)
                if (d.Id == id) return d;
        }
        return null;
    }

    private static T? Match<T>(IReadOnlyList<T> src, string name, Func<T, string> primary,
                               Func<T, string> secondary) where T : class
    {
        if (string.IsNullOrWhiteSpace(name) || src.Count == 0) return null;

        T? byPrimary = null, bySecondary = null;
        foreach (var x in src)
        {
            if (string.Equals(primary(x), name, StringComparison.Ordinal)) return x;
            if (bySecondary == null && string.Equals(secondary(x), name, StringComparison.Ordinal)) bySecondary = x;
        }
        if (bySecondary != null) return bySecondary;

        string key = Squash(name);
        foreach (var x in src)
            if (Squash(primary(x)) == key) return x;

        foreach (var x in src)
            if (Squash(primary(x)).StartsWith(key, StringComparison.Ordinal)) { byPrimary = x; break; }

        if (byPrimary != null) return byPrimary;

        foreach (var x in src)
            if (Squash(primary(x)).Contains(key, StringComparison.Ordinal)) { byPrimary = x; break; }
        return byPrimary;
    }

    private static string Squash(string s) => new(s.Where(c => !char.IsWhiteSpace(c)).ToArray());
}
