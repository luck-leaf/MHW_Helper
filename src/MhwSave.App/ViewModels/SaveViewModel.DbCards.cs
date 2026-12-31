using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MhwSave.Core;
using MhwSave.Core.Hud;

namespace MhwSave.App.ViewModels;

/// <summary>一「行」带图标的文字（技能行 / 每级效果行 / 弱点行通用）。</summary>
public sealed class DbIconLine
{
    public BitmapSource? Icon { get; init; }
    public string Text { get; init; } = "";
    public string Tail { get; init; } = "";
    public int Stars { get; init; }
}

/// <summary>带图标的小芯片（护石的素材 / 解锁条件，怪物的弱点 / 栖息地都复用）。</summary>
public sealed class DbIconChip
{
    public BitmapSource? Icon { get; init; }
    public string Text { get; init; } = "";
    public bool HasIcon => Icon != null;
}

/// <summary>护石卡里「当前等级带的技能」块：六边形图标 + 名字 + Lv + 该级效果描述。</summary>
public sealed class CharmSkillBlock
{
    public BitmapSource? Icon { get; init; }
    public string Name { get; init; } = "";
    public string LevelText { get; init; } = "";
    public string Desc { get; init; } = "";
    public bool HasDesc => Desc.Length > 0;
}

/// <summary>护石卡里的等级块：点一下把整张卡切到那一级。</summary>
public sealed class DbCharmLevel : INotifyPropertyChanged
{
    private bool _selected;

    public int Level { get; init; }

    /// <summary>等级块用罗马数字，和游戏里的强化等级块一致。</summary>
    public string Label => Roman(Level);

    private static string Roman(int n)
    {
        if (n <= 0) return "—";
        if (n > 12) return n.ToString();
        string[] r = { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII" };
        return r[n];
    }

    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>
/// 护石卡：同名不同级合成一张，卡里一排等级块，点哪级就显示哪级的技能 / 稀有度 / 解锁条件。
/// 数据里的护石名是「耐毒护石1/2/3」，所以按「去掉结尾数字」分组。
/// </summary>
public sealed class DbCharmCard : INotifyPropertyChanged
{
    private sealed class LevelData
    {
        public int Level { get; init; }
        public CharmDto Dto { get; init; } = new();
    }

    private readonly Dictionary<int, LevelData> _byLevel = new();
    private readonly Func<string, int, string>? _descOf;

    public string GroupName { get; init; } = "";
    public string Icon { get; init; } = "";
    public BitmapSource? IconImage { get; init; }
    public IReadOnlyList<DbCharmLevel> LevelChips { get; private set; } = Array.Empty<DbCharmLevel>();
    public ObservableCollection<DbIconLine> SkillLines { get; } = new();
    public ObservableCollection<CharmSkillBlock> SkillBlocks { get; } = new();
    public ObservableCollection<DbIconChip> MaterialChips { get; } = new();
    public ObservableCollection<DbIconChip> UnlockChips { get; } = new();

    private int _level;
    private string _rarityText = "";
    private string _rarityBadge = "";
    private Brush _rarityTint = new SolidColorBrush(Color.FromRgb(0x9B, 0x7B, 0xE8));
    private string _unlockText = "";
    private string _craftText = "";
    private string _materialText = "";
    private string _costText = "";

    public DbCharmCard(string groupName, IEnumerable<CharmDto> members, Func<string, int, string>? descOf = null)
    {
        _descOf = descOf;
        GroupName = groupName;
        var list = members.ToList();
        Icon = list.Count > 0 ? list[0].Name : groupName;
        IconImage = IconProvider.Get("charms", Icon);

        var chips = new List<DbCharmLevel>();
        foreach (var c in list)
        {
            int lv = ParseLevel(c);
            if (_byLevel.ContainsKey(lv)) continue;
            _byLevel[lv] = new LevelData { Level = lv, Dto = c };
            chips.Add(new DbCharmLevel { Level = lv });
        }
        LevelChips = chips.OrderBy(x => x.Level).ToList();
        if (LevelChips.Count > 0) Select(LevelChips[0].Level);
    }

    private static int ParseLevel(CharmDto c)
    {
        var m = Regex.Match(c.Name, @"(\d+)$");
        if (m.Success && int.TryParse(m.Groups[1].Value, out var v)) return v;
        return c.Skills.Count > 0 ? c.Skills.Max(s => s.Level) : 0;
    }

    public void Select(int level)
    {
        if (!_byLevel.TryGetValue(level, out var data)) return;
        _level = level;
        foreach (var chip in LevelChips) chip.IsSelected = chip.Level == level;

        var d = data.Dto;
        _rarityText = d.Rarity <= 0 ? "—" : "R" + d.Rarity;
        _rarityBadge = d.Rarity <= 0 ? "" : "RARE " + d.Rarity;
        _rarityTint = RarityBrush(d.Rarity);
        _craftText = d.Predecessor.Length > 0
            ? "强化 · 前置「" + d.Predecessor + "」"
            : (d.Craftable ? "可直接制作" : "不可制作");
        _unlockText = d.UnlockMaterials.Count > 0
            ? "解锁：" + string.Join("、", d.UnlockMaterials)
            : "无额外解锁条件";
        _materialText = d.Materials.Count == 0 ? "" : "素材：" + MaterialFmt.JoinCell(d.Materials);

        SkillLines.Clear();
        SkillBlocks.Clear();
        foreach (var s in d.Skills)
        {
            var ic = IconProvider.SkillIcon(s.Name);
            SkillLines.Add(new DbIconLine
            {
                Icon = ic,
                Text = s.Name,
                Tail = "Lv" + s.Level,
            });
            SkillBlocks.Add(new CharmSkillBlock
            {
                Icon = ic,
                Name = s.Name,
                LevelText = "Lv" + s.Level,
                Desc = _descOf?.Invoke(s.Name, s.Level) ?? "",
            });
        }

        MaterialChips.Clear();
        var mats = d.Materials;
        int shown = mats.Count <= 3 ? mats.Count : 2;
        foreach (var m in mats.Take(shown))
            MaterialChips.Add(new DbIconChip
            {
                Icon = IconProvider.Get("items", m.Name),
                Text = m.Qty > 0 ? m.Name + " ×" + m.Qty : m.Name,
            });
        if (mats.Count > shown)
            MaterialChips.Add(new DbIconChip { Text = "…等 " + mats.Count + " 种" });

        UnlockChips.Clear();
        foreach (var name in d.UnlockMaterials)
            UnlockChips.Add(new DbIconChip { Icon = IconProvider.Get("items", name), Text = name });

        Raise(nameof(SelectedLevel));
        Raise(nameof(RarityText));
        Raise(nameof(RarityBadge));
        Raise(nameof(RarityTint));
        Raise(nameof(CraftText));
        Raise(nameof(UnlockText));
        Raise(nameof(MaterialText));
        Raise(nameof(HasMaterials));
        Raise(nameof(HasUnlockChips));
        Raise(nameof(HasMaterialChips));
    }

    /// <summary>稀有度配色：和游戏里「RARE N」胶囊一致的分档。</summary>
    private static Brush RarityBrush(int rarity)
    {
        Color c = rarity switch
        {
            <= 4 => Color.FromRgb(0x5B, 0x9B, 0xD5),
            <= 6 => Color.FromRgb(0x9B, 0x7B, 0xE8),
            <= 8 => Color.FromRgb(0xE0, 0xA0, 0x60),
            _ => Color.FromRgb(0xE0, 0x65, 0x4E),
        };
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public int SelectedLevel => _level;

    /// <summary>当前选中等级对应的原始护石条目（点卡片开二级页面用）。</summary>
    public CharmDto? Current => _byLevel.TryGetValue(_level, out var d) ? d.Dto : null;
    public string RarityText => _rarityText;
    public string RarityBadge => _rarityBadge;
    public Brush RarityTint => _rarityTint;
    public string TotalLevelText => LevelChips.Count <= 1 ? "单级" : "共 " + LevelChips.Count + " 级";
    public bool HasUnlockChips => UnlockChips.Count > 0;
    public bool HasMaterialChips => MaterialChips.Count > 0;
    public string CraftText => _craftText;
    public string UnlockText => _unlockText;
    public string MaterialText => _materialText;
    public bool HasMaterials => _materialText.Length > 0;
    public string CostText => _costText;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>词条（装备技能）卡：竖卡，名字 + 等级上限 + 效果 + 每一级效果。</summary>
public sealed class DbSkillCard
{
    public SkillDto? Dto { get; init; }
    public string Name { get; init; } = "";
    public BitmapSource? Icon { get; init; }
    public string MaxText { get; init; } = "";
    public string Desc { get; init; } = "";
    public string SeriesTag { get; init; } = "";
    public bool IsSeries { get; init; }
    public IReadOnlyList<DbIconLine> Ranks { get; init; } = Array.Empty<DbIconLine>();
    public string RankMore { get; init; } = "";
    public bool HasRankMore => RankMore.Length > 0;

    /// <summary>词条库里没有稀有度字段，卡片右上角这一格用「最上级 / 等级上限」代替，这里给说明用。</summary>
    public string RankNote => "词条库未收录稀有度，这里显示等级上限";

    public static DbSkillCard Build(SkillDto s, int maxRankLines = 3)
    {
        var ranks = s.Ranks
            .OrderBy(r => r.Level)
            .Select(r => new DbIconLine
            {
                Icon = null,
                Text = r.LevelText,
                Tail = string.IsNullOrWhiteSpace(r.Text) ? "—" : r.Text,
            })
            .ToList();

        var shown = ranks.Count <= maxRankLines ? ranks : ranks.Take(maxRankLines).ToList();
        return new DbSkillCard
        {
            Dto = s,
            Name = s.Name,
            Icon = IconProvider.SkillIcon(s.Name),
            MaxText = s.MaxLevel > 0 ? "最高等级 LV：" + s.MaxLevel : "—",
            Desc = s.EffectText,
            IsSeries = s.IsSeries,
            SeriesTag = s.IsSeries ? "套装" : "",
            Ranks = shown,
            RankMore = ranks.Count > maxRankLines ? $"…等 {ranks.Count} 级" : "",
        };
    }
}

/// <summary>怪物卡：头像 + 名字 + 物种（小型怪就写「小型」）+ 弱点属性 + 栖息地。</summary>
public sealed class DbMonsterCard
{
    public MonsterDto? Dto { get; init; }
    private static readonly (string Key, string Cn)[] Elements =
    {
        ("fire", "火"), ("water", "水"), ("thunder", "雷"), ("ice", "冰"), ("dragon", "龙"),
    };

    public string Name { get; init; } = "";
    public BitmapSource? Icon { get; init; }
    public string SpeciesText { get; init; } = "";
    public IReadOnlyList<DbIconLine> WeakLines { get; init; } = Array.Empty<DbIconLine>();
    public string HabitatText { get; init; } = "";
    public string DangerText { get; init; } = "";
    /// <summary>弱点芯片：每个属性一个胶囊（图标 + 星级）。</summary>
    public IReadOnlyList<DbIconChip> WeakChips { get; init; } = Array.Empty<DbIconChip>();
    /// <summary>栖息地芯片：每个地点一个胶囊。</summary>
    public IReadOnlyList<DbIconChip> HabitatChips { get; init; } = Array.Empty<DbIconChip>();

    public static DbMonsterCard Build(MonsterDto m)
    {
        var hud = MonsterHudCatalog.ByName(m.Name);
        var em = IconProvider.MonsterEmByName(m.Name) ?? hud?.Em;
        var weak = new List<DbIconLine>();
        foreach (var e in Elements)
        {
            int stars = m.Res.TryGetValue(e.Key, out var v) ? v : (hud != null ? hud.Star(e.Key) : 0);
            if (stars <= 0) continue;
            weak.Add(new DbIconLine
            {
                Icon = IconProvider.ElementIcon(e.Key),
                Text = e.Cn,
                Tail = stars + "★",
                Stars = stars,
            });
        }
        weak = weak.OrderByDescending(w => w.Stars).ToList();

        string species = m.Size == "small" || string.IsNullOrWhiteSpace(m.Species)
            ? (m.Size == "small" ? "小型" : "—")
            : m.Species;

        return new DbMonsterCard
        {
            Dto = m,
            Name = m.Name,
            Icon = IconProvider.GetMonsterIcon(em),
            SpeciesText = species,
            WeakLines = weak,
            WeakChips = weak.Take(2).Select(w => new DbIconChip
            {
                Icon = w.Icon,
                Text = new string('★', Math.Clamp(w.Stars, 1, 3)),
            }).ToList(),
            HabitatChips = m.HabitatText
                .Split(new[] { "、", ",", "，", "/" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(h => h.Trim())
                .Where(h => h.Length > 0)
                .Select(h => new DbIconChip { Text = h })
                .ToList(),
            HabitatText = m.HabitatText,
            DangerText = m.DangerText,
        };
    }
}

/// <summary>百科四张卡片区（护石 / 素材 / 词条 / 怪物）的模型与尺寸：卡宽随窗口宽变，列数先变再改尺寸。</summary>
public sealed partial class SaveViewModel
{
    public BulkObservableCollection<DbCardRow<DbCharmCard>> DbCharmCardRows { get; } = new();
    public BulkObservableCollection<DbCardRow<DecoRow>> DbDecoCardRows { get; } = new();
    public BulkObservableCollection<DbCardRow<ItemDto>> DbItemCardRows { get; } = new();
    public BulkObservableCollection<DbCardRow<DbSkillCard>> DbSkillCardRows { get; } = new();
    public BulkObservableCollection<DbCardRow<DbMonsterCard>> DbMonsterCardRows { get; } = new();

    private readonly List<DbCharmCard> _charmCards = new();
    private readonly List<DecoRow> _decoCards = new();
    private readonly List<ItemDto> _itemCards = new();
    private readonly List<DbSkillCard> _skillCards = new();
    private readonly List<DbMonsterCard> _monsterCards = new();
    private int _charmPerRow = 4;
    private int _decoPerRow = 5;
    private int _itemPerRow = 3;
    private int _skillPerRow = 4;
    private int _monsterPerRow = 3;

    internal void SetDbCharmCards(IReadOnlyList<DbCharmCard> cards)
    {
        _charmCards.Clear();
        _charmCards.AddRange(cards);
        DbCharmCardRows.ReplaceAll(DbCardRowBuilder.Chunk(_charmCards, _charmPerRow));
    }

    internal void SetDbDecoCards(IReadOnlyList<DecoRow> cards)
    {
        _decoCards.Clear();
        _decoCards.AddRange(cards);
        DbDecoCardRows.ReplaceAll(DbCardRowBuilder.Chunk(_decoCards, _decoPerRow));
    }

    internal void SetDbItemCards(IReadOnlyList<ItemDto> cards)
    {
        _itemCards.Clear();
        _itemCards.AddRange(cards);
        DbItemCardRows.ReplaceAll(DbCardRowBuilder.Chunk(_itemCards, _itemPerRow));
    }

    internal void SetDbSkillCards(IReadOnlyList<DbSkillCard> cards)
    {
        _skillCards.Clear();
        _skillCards.AddRange(cards);
        DbSkillCardRows.ReplaceAll(DbCardRowBuilder.Chunk(_skillCards, _skillPerRow));
    }

    internal void SetDbMonsterCards(IReadOnlyList<DbMonsterCard> cards)
    {
        _monsterCards.Clear();
        _monsterCards.AddRange(cards);
        DbMonsterCardRows.ReplaceAll(DbCardRowBuilder.Chunk(_monsterCards, _monsterPerRow));
    }

    private const double CardGap = 9;

    // 设计基准：可编辑画板回传的坐标就是按这套尺寸量的，实际卡宽不同就整体等比缩放
    private const double CharmDesignW = 240, CharmDesignH = 100;
    private const double ItemDesignW = 303, ItemDesignH = 94;
    private const double SkillDesignW = 303, SkillDesignH = 222;
    private const double MonsterDesignW = 320, MonsterDesignH = 90;

    private double _dbCharmCardWidth = CharmDesignW;
    public double DbCharmCardWidth
    {
        get => _dbCharmCardWidth;
        private set
        {
            if (Math.Abs(value - _dbCharmCardWidth) < 0.5) return;
            _dbCharmCardWidth = value;
            OnPropertyChanged(nameof(DbCharmCardWidth));
            OnPropertyChanged(nameof(DbCharmCardHeight));
            OnPropertyChanged(nameof(DbCharmIconSize));
            OnPropertyChanged(nameof(DbCharmNameFont));
            OnPropertyChanged(nameof(DbCharmTextFont));
            OnPropertyChanged(nameof(DbCharmSkillFont));
            OnPropertyChanged(nameof(CharmIcoMargin));
            OnPropertyChanged(nameof(CharmNameMargin));
            OnPropertyChanged(nameof(CharmNameWidth));
            OnPropertyChanged(nameof(CharmLevelsMargin));
            OnPropertyChanged(nameof(CharmLevelsWidth));
            OnPropertyChanged(nameof(CharmSkillMargin));
            OnPropertyChanged(nameof(CharmSkillWidth));
        }
    }

    private double CharmScale => DbCharmCardWidth / CharmDesignW;
    public double DbCharmCardHeight => Math.Round(CharmDesignH * CharmScale);
    public double DbCharmIconSize => Math.Round(34 * CharmScale);
    public double DbCharmNameFont => Math.Round(15 * CharmScale * 2) / 2;
    /// <summary>芯片 / 描述 / 等级块的小字。</summary>
    public double DbCharmTextFont => Math.Round(11 * CharmScale * 2) / 2;
    /// <summary>技能块里的技能名。</summary>
    public double DbCharmSkillFont => Math.Round(12 * CharmScale * 2) / 2;

    // 护石卡部件坐标（画板回传：图标 8,13 / 名字 48,7 / 等级块 48,30 / 技能块 6,57）
    public Thickness CharmIcoMargin => new(8 * CharmScale, 13 * CharmScale, 0, 0);
    public Thickness CharmNameMargin => new(48 * CharmScale, 7 * CharmScale, 0, 0);
    public double CharmNameWidth => (CharmDesignW - 2 - 48 - 4) * CharmScale;
    public Thickness CharmLevelsMargin => new(48 * CharmScale, 30 * CharmScale, 0, 0);
    public double CharmLevelsWidth => CharmNameWidth;
    public Thickness CharmSkillMargin => new(6 * CharmScale, 57 * CharmScale, 0, 0);
    public double CharmSkillWidth => (CharmDesignW - 2 - 6 - 6) * CharmScale;

    private double _dbItemCardWidth = ItemDesignW;
    public double DbItemCardWidth
    {
        get => _dbItemCardWidth;
        private set
        {
            if (Math.Abs(value - _dbItemCardWidth) < 0.5) return;
            _dbItemCardWidth = value;
            OnPropertyChanged(nameof(DbItemCardWidth));
            OnPropertyChanged(nameof(DbItemCardHeight));
            OnPropertyChanged(nameof(DbItemIconSize));
            OnPropertyChanged(nameof(DbItemNameFont));
            OnPropertyChanged(nameof(ItemIcoMargin));
            OnPropertyChanged(nameof(ItemNameMargin));
            OnPropertyChanged(nameof(ItemNameWidth));
            OnPropertyChanged(nameof(ItemDescMargin));
            OnPropertyChanged(nameof(ItemDescWidth));
            OnPropertyChanged(nameof(ItemRarityMargin));
            OnPropertyChanged(nameof(ItemPriceMargin));
        }
    }

    private double ItemScale => DbItemCardWidth / ItemDesignW;
    public double DbItemCardHeight => Math.Round(ItemDesignH * ItemScale);
    public double DbItemIconSize => Math.Round(42 * ItemScale);
    public double DbItemNameFont => Math.Round(15 * ItemScale * 2) / 2;

    // 素材卡部件坐标（画板回传：图标 10,8 / 介绍 57,8 / 名字 12,55 / 售价右下）
    public Thickness ItemIcoMargin => new(10 * ItemScale, 8 * ItemScale, 0, 0);
    public Thickness ItemDescMargin => new(57 * ItemScale, 8 * ItemScale, 0, 0);
    public double ItemDescWidth => (ItemDesignW - 2 - 57 - 8) * ItemScale;
    public Thickness ItemNameMargin => new(12 * ItemScale, 55 * ItemScale, 0, 0);
    /// <summary>名字这一行要给右侧的品阶胶囊和售价让位，名字本身留 100 逻辑像素给胶囊。</summary>
    public double ItemNameWidth => (ItemDesignW - 2 - 12 - 100) * ItemScale;
    /// <summary>品阶胶囊：名字下方，和护石卡一样是透明底 + 品阶色描边。</summary>
    public Thickness ItemRarityMargin => new(12 * ItemScale, 75 * ItemScale, 0, 0);
    public Thickness ItemPriceMargin => new(0, 58 * ItemScale, 7 * ItemScale, 0);

    private double _dbSkillCardWidth = SkillDesignW;
    public double DbSkillCardWidth
    {
        get => _dbSkillCardWidth;
        private set
        {
            if (Math.Abs(value - _dbSkillCardWidth) < 0.5) return;
            _dbSkillCardWidth = value;
            OnPropertyChanged(nameof(DbSkillCardWidth));
            OnPropertyChanged(nameof(DbSkillCardHeight));
            OnPropertyChanged(nameof(DbSkillIconSize));
            OnPropertyChanged(nameof(DbSkillNameFont));
            OnPropertyChanged(nameof(DbSkillRankFont));
            OnPropertyChanged(nameof(DbSkillRankTagFont));
            OnPropertyChanged(nameof(DbSkillDescFont));
            OnPropertyChanged(nameof(DbSkillMaxFont));
            OnPropertyChanged(nameof(SkillBodyWidth));
            OnPropertyChanged(nameof(SkillHeadMargin));
            OnPropertyChanged(nameof(SkillMaxMargin));
            OnPropertyChanged(nameof(SkillEffectMargin));
            OnPropertyChanged(nameof(SkillEffectHeight));
            OnPropertyChanged(nameof(SkillRanksMargin));
            OnPropertyChanged(nameof(SkillMoreMargin));
        }
    }

    private double SkillScale => DbSkillCardWidth / SkillDesignW;
    public double DbSkillCardHeight => Math.Round(SkillDesignH * SkillScale);
    public double DbSkillIconSize => Math.Round(26 * SkillScale);
    public double DbSkillNameFont => Math.Round(20 * SkillScale * 2) / 2;
    public double DbSkillRankFont => Math.Round(16.5 * SkillScale * 2) / 2;
    public double DbSkillRankTagFont => Math.Round(14 * SkillScale * 2) / 2;
    public double DbSkillDescFont => Math.Round(15.5 * SkillScale * 2) / 2;
    public double DbSkillMaxFont => Math.Round(14.5 * SkillScale * 2) / 2;

    // 词条卡部件坐标（画板回传：标题 10,9 / 最上级 10,34 / 效果 10,56 / 每级 10,90 / 更多 10,168）
    // 字号整体放大后，下面各块依次下移，卡高 196 → 222
    public double SkillBodyWidth => (SkillDesignW - 2 - 10 - 10) * SkillScale;
    public Thickness SkillHeadMargin => new(10 * SkillScale, 9 * SkillScale, 0, 0);
    public Thickness SkillMaxMargin => new(10 * SkillScale, 36 * SkillScale, 0, 0);
    public Thickness SkillEffectMargin => new(10 * SkillScale, 58 * SkillScale, 0, 0);
    public double SkillEffectHeight => 46 * SkillScale;
    public Thickness SkillRanksMargin => new(10 * SkillScale, 108 * SkillScale, 0, 0);
    public Thickness SkillMoreMargin => new(10 * SkillScale, 202 * SkillScale, 0, 0);

    private double _dbMonsterCardWidth = MonsterDesignW;
    public double DbMonsterCardWidth
    {
        get => _dbMonsterCardWidth;
        private set
        {
            if (Math.Abs(value - _dbMonsterCardWidth) < 0.5) return;
            _dbMonsterCardWidth = value;
            OnPropertyChanged(nameof(DbMonsterCardWidth));
            OnPropertyChanged(nameof(DbMonsterCardHeight));
            OnPropertyChanged(nameof(DbMonsterIconSize));
            OnPropertyChanged(nameof(DbMonsterNameFont));
            OnPropertyChanged(nameof(MonIcoMargin));
            OnPropertyChanged(nameof(MonNameMargin));
            OnPropertyChanged(nameof(MonNameWidth));
            OnPropertyChanged(nameof(MonWeakMargin));
            OnPropertyChanged(nameof(MonWeakWidth));
            OnPropertyChanged(nameof(MonHabitatMargin));
        }
    }

    private double MonsterScale => DbMonsterCardWidth / MonsterDesignW;
    public double DbMonsterCardHeight => Math.Round(MonsterDesignH * MonsterScale);
    public double DbMonsterIconSize => Math.Round(62 * MonsterScale);
    public double DbMonsterNameFont => Math.Round(15 * MonsterScale * 2) / 2;

    // 怪物卡部件坐标（画板回传：头像 10,8 / 名字 79,6 / 弱点 79,30 / 栖息地 79,53）
    public Thickness MonIcoMargin => new(10 * MonsterScale, 8 * MonsterScale, 0, 0);
    public Thickness MonNameMargin => new(79 * MonsterScale, 6 * MonsterScale, 0, 0);
    public double MonNameWidth => (MonsterDesignW - 2 - 79 - 10) * MonsterScale;
    public Thickness MonWeakMargin => new(79 * MonsterScale, 30 * MonsterScale, 0, 0);
    public double MonWeakWidth => MonNameWidth;
    public Thickness MonHabitatMargin => new(79 * MonsterScale, 53 * MonsterScale, 0, 0);

    /// <summary>
    /// 按当前页签和可用宽度算每行张数与卡宽；列数或宽度变化时按新列数把卡片重新分块，
    /// 外层虚拟化列表只会实例化可视区那几行，而不是一次生成整页所有卡片的视觉树。
    /// </summary>
    public void ResizeDbCards(int tab, double availWidth)
    {
        if (availWidth < 220 || double.IsNaN(availWidth)) return;
        switch (tab)
        {
            case 3:
            {
                // 护石卡：默认窗口就要排满 4 张，宽度按均分收窄；窗口变宽再增加每行张数
                var (perRow, width) = FixedLayout(availWidth, CharmDesignW, 4, 8);
                bool changed = perRow != _charmPerRow || Math.Abs(width - DbCharmCardWidth) >= 0.5;
                _charmPerRow = perRow;
                DbCharmCardWidth = width;
                if (changed && _charmCards.Count > 0)
                    DbCharmCardRows.ReplaceAll(DbCardRowBuilder.Chunk(_charmCards, _charmPerRow));
                break;
            }
            case 4:
            {
                int perRow = Math.Clamp((int)Math.Floor((availWidth + CardGap) / (176 + CardGap)), 2, 9);
                double width = Math.Clamp(Math.Floor((availWidth + CardGap) / perRow) - CardGap, 176, 250);
                bool changed = perRow != _decoPerRow || Math.Abs(width - DbDecoCardWidth) >= 0.5;
                _decoPerRow = perRow;
                DbDecoCardWidth = width;
                if (changed && _decoCards.Count > 0)
                    DbDecoCardRows.ReplaceAll(DbCardRowBuilder.Chunk(_decoCards, _decoPerRow));
                break;
            }
            case 5:
            {
                var (perRow, width) = FixedLayout(availWidth, ItemDesignW, 2, 8);
                bool changed = perRow != _itemPerRow || Math.Abs(width - DbItemCardWidth) >= 0.5;
                _itemPerRow = perRow;
                DbItemCardWidth = width;
                if (changed && _itemCards.Count > 0)
                    DbItemCardRows.ReplaceAll(DbCardRowBuilder.Chunk(_itemCards, _itemPerRow));
                break;
            }
            case 6:
            {
                // 词条卡：三张铺满一行（按列数均分可用宽，不受设计宽上限），卡内文字随之等比放大
                int perRow = Math.Clamp((int)Math.Floor((availWidth + CardGap) / (SkillDesignW + CardGap)), 3, 9);
                double width = Math.Floor((availWidth + CardGap) / perRow) - CardGap;
                bool changed = perRow != _skillPerRow || Math.Abs(width - DbSkillCardWidth) >= 0.5;
                _skillPerRow = perRow;
                DbSkillCardWidth = width;
                if (changed && _skillCards.Count > 0)
                    DbSkillCardRows.ReplaceAll(DbCardRowBuilder.Chunk(_skillCards, _skillPerRow));
                break;
            }
            case 7:
            {
                var (perRow, width) = FixedLayout(availWidth, MonsterDesignW, 3, 7);
                bool changed = perRow != _monsterPerRow || Math.Abs(width - DbMonsterCardWidth) >= 0.5;
                _monsterPerRow = perRow;
                DbMonsterCardWidth = width;
                if (changed && _monsterCards.Count > 0)
                    DbMonsterCardRows.ReplaceAll(DbCardRowBuilder.Chunk(_monsterCards, _monsterPerRow));
                break;
            }
        }
    }

    /// <summary>
    /// 卡片保持画板里定的设计宽，窗口宽了就多排几张；只有窗口窄到放不下时才按均分收窄。
    /// 返回实际每行张数（超宽时不受 maxCols 限制，继续按设计宽排满一行）。
    /// </summary>
    private static (int PerRow, double Width) FixedLayout(double avail, double designWidth, int minCols, int maxCols)
    {
        int fit = (int)Math.Floor((avail + CardGap) / (designWidth + CardGap));
        int cols = Math.Clamp(fit, minCols, maxCols);
        double even = Math.Floor((avail + CardGap) / cols) - CardGap;
        double width = Math.Min(designWidth, even);
        int perRow = Math.Max(1, (int)Math.Floor((avail + CardGap) / (width + CardGap)));
        return (perRow, width);
    }

    /// <summary>护石库里没本地化的条目（只有英文名、也没图标）不上列表。</summary>
    private static bool HasChineseName(string? s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        foreach (var ch in s)
            if (ch >= '\u4E00' && ch <= '\u9FFF') return true;
        return false;
    }

    /// <summary>素材库里的占位条目（？？？ 系列、Unavailable）：既没有实际用途也没有获取途径，不参与列表。</summary>
    private static bool IsPlaceholderItem(ItemDto i)
    {
        var name = i.Name ?? "";
        var desc = (i.Desc ?? "").Trim();
        return name.Contains("？？？") || name == "Unavailable" || desc == "Unavailable";
    }

    private List<DbCharmCard> BuildDbCharmCards(IEnumerable<CharmDto> rows, MhwDatabase db)
    {
        // 技能效果描述不在护石库里，按「技能名 + 等级」到词条库的每一级效果里取
        var rankMap = new Dictionary<string, Dictionary<int, string>>(StringComparer.Ordinal);
        foreach (var s in db.Skills)
        {
            var per = new Dictionary<int, string>();
            foreach (var r in s.Ranks) per[r.Level] = r.Text;
            rankMap[s.Name] = per;
        }

        string DescOf(string name, int lv)
            => rankMap.TryGetValue(name, out var per) && per.TryGetValue(lv, out var txt) ? txt : "";

        return rows.GroupBy(c => Regex.Replace(c.Name, @"\d+$", ""))
            .Select(g => new DbCharmCard(g.Key, g, DescOf))
            .ToList();
    }
}
