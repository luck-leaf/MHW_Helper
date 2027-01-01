using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MhwSave.Core;
using MhwSave.Core.Loadout;

namespace MhwSave.App.ViewModels;

/// <summary>技能搜索列表里的一项。</summary>
public sealed class SkillPick
{
    public string Name { get; init; } = "";
    public int MaxLevel { get; init; } = 1;
    /// <summary>true = 套装技能（靠穿同系列件数触发，不能靠珠子补）。</summary>
    public bool IsSetBonus { get; init; }
    /// <summary>技能描述（搜索结果第二行，也参与搜索匹配）。</summary>
    public string Desc { get; init; } = "";
    public string Text => $"{Name}";
    public string LevelText => IsSetBonus ? $"套装 Lv{MaxLevel}" : $"Lv{MaxLevel}";
    public bool HasDesc => !string.IsNullOrWhiteSpace(Desc);
}

/// <summary>已选的目标技能一行。顺序即优先级：越靠上越优先满足。</summary>
public sealed class GoalRow : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name { get; init; } = "";
    public int MaxLevel { get; init; } = 1;
    /// <summary>true = 套装技能：等级由同系列件数决定，加目标时默认取最低档。</summary>
    public bool IsSetBonus { get; init; }

    private int _order = 1;
    /// <summary>优先级序号（1 最高），移动后由父级重排。</summary>
    public int Order
    {
        get => _order;
        set
        {
            if (_order == value) return;
            _order = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Order)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OrderText)));
        }
    }
    public string OrderText => Order.ToString();

    private GoalTier _tier = GoalTier.Want;
    /// <summary>要求强度：必须 / 尽量 / 加分。切换后整张列表按要求重排。</summary>
    public GoalTier Tier
    {
        get => _tier;
        set
        {
            if (_tier == value) return;
            _tier = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Tier)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TierText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsMust)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsWant)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBonus)));
        }
    }

    public bool IsMust => _tier == GoalTier.Must;
    public bool IsWant => _tier == GoalTier.Want;
    public bool IsBonus => _tier == GoalTier.Bonus;

    public string TierText => _tier switch
    {
        GoalTier.Must => "必须",
        GoalTier.Bonus => "加分",
        _ => "尽量",
    };

    private int _level = 1;
    public int Level
    {
        get => _level;
        set
        {
            int v = Math.Clamp(value, 1, Math.Max(1, MaxLevel));
            if (_level == v) return;
            _level = v;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Level)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LevelText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsMax)));
        }
    }

    public string LevelText => $"Lv{Level}";
    public bool IsMax => Level >= MaxLevel;
}

/// <summary>武器一级下拉：武器类型。「不限类型」的 TypeCn 为 null。</summary>
public sealed class WeaponTypeOption
{
    public string Text { get; init; } = "";
    public string? TypeCn { get; init; }
    public override string ToString() => Text;
}

/// <summary>武器二级下拉：一条衍生线（火龙弓 / 铁弓 这种）。</summary>
public sealed class WeaponTreeOption
{
    public string Text { get; init; } = "";
    public WeaponTree? Tree { get; init; }
    public override string ToString() => Text;
}

/// <summary>武器三级下拉：衍生树里的某一把具体武器，选中即确定。</summary>
public sealed class WeaponItemOption
{
    public string Text { get; init; } = "";
    public WeaponDto? Weapon { get; init; }


    public override string ToString() => Text;
}

/// <summary>护石列表里的一项。</summary>
public sealed class CharmPick
{
    public string Name { get; init; } = "";
    public string SubText { get; init; } = "";
    public bool IsAuto { get; init; }
    public string Text => IsAuto ? "自动（按目标择优）" : Name;
}

/// <summary>稀有度上限下拉项。</summary>
public sealed class RarityPick
{
    public int Value { get; init; } = 12;
    public string Text { get; init; } = "";

    /// <summary>「按存档解锁」：只放加工屋位图里真的解锁了的装备进候选（防具位图由存档直接读出）。</summary>
    public bool UnlockedOnly { get; init; }

    // 下拉框收起时直接拿对象当文本渲染，这里兜住，避免显示成类型名
    public override string ToString() => Text;
}

/// <summary>配装取向下拉项。</summary>
public sealed class LoadoutModePick
{
    public LoadoutMode Value { get; init; } = LoadoutMode.GearFirst;
    public string Text { get; init; } = "";
    public string Hint { get; init; } = "";
    public override string ToString() => Text;
}

/// <summary>「排除词条」里的一个已排除项。</summary>
public sealed class ExcludeRow
{
    public string Name { get; init; } = "";
}

/// <summary>「排除装备」候选列表里的一行（防具或护石）。</summary>
public sealed class EquipPickRow
{
    public string Name { get; init; } = "";
    /// <summary>副标题：部位 · 稀有度，或「护石 · R12」。</summary>
    public string SubText { get; init; } = "";
    public override string ToString() => Name;
}

/// <summary>配置库弹窗里的一条配置（一条完整的配装要求）。</summary>
public sealed class ConfigSlotRow
{
    public string SlotNo { get; init; } = "";
    public LoadoutPreset Preset { get; init; } = null!;
    public string Name { get; init; } = "";
    public string Summary { get; init; } = "";
    public string UpdatedText { get; init; } = "";
    /// <summary>是不是当前正在用的那套（行上标个「当前」）。</summary>
    public bool IsCurrent { get; init; }
    /// <summary>true = 弹窗在「保存配置」模式：行上只有「覆盖」，没有载入/改名/删除。</summary>
    public bool SaveMode { get; init; }
    public bool AllowLoad => !SaveMode;
    public bool AllowManage => !SaveMode;
    public bool AllowOverwrite => SaveMode;
    public string SubLine => string.IsNullOrEmpty(UpdatedText) ? Summary : $"{Summary} · {UpdatedText}";
}

/// <summary>方案卡里的一件防具。</summary>
public sealed class PieceRow
{
    public string PartCn { get; init; } = "";
    public string Name { get; init; } = "";
    public string SlotText { get; init; } = "—";
    public string SkillText { get; init; } = "—";
    /// <summary>所属套装技能名（如「黑龙的传说」），用来在装备行上标一下这套是哪个系列。</summary>
    public string SetTag { get; init; } = "";
    public bool HasSetTag => !string.IsNullOrEmpty(SetTag);

    /// <summary>对应的防具资料，点这一行时打开详情用；库里查不到则为 null（行不可点）。</summary>
    public ArmorPieceDto? Piece { get; init; }
    public bool CanOpen => Piece != null;
}

/// <summary>方案卡里的一条珠子。</summary>
public sealed class DecoLine
{
    public string HostName { get; init; } = "";
    public string Text { get; init; } = "";
    /// <summary>珠子本名（不带孔位/加成），用来取图标。</summary>
    public string IconName { get; init; } = "";
    /// <summary>实际插入的孔位等级。</summary>
    public int SlotLevel { get; init; }

    /// <summary>对应的珠子资料，点这一行时打开详情用；查不到则为 null（行不可点）。</summary>
    public DecorationCatalog.DecoInfo? Info { get; init; }
    public bool CanOpen => Info != null;
}

/// <summary>装备行右侧的一条孔位条（已插珠子或空孔）。</summary>
public sealed class EquipSlotBar
{
    public int SlotLevel { get; init; }
    public bool IsEmpty { get; init; }
    /// <summary>已插时是「珠子名【孔级】」，空孔时是「空孔【孔级】」。</summary>
    public string Label { get; init; } = "";
    public string GainText { get; init; } = "";
    public string ToolTipText { get; init; } = "";
    public BitmapSource? IconImage { get; init; }
    public DecorationCatalog.DecoInfo? Info { get; init; }
    public bool CanOpen => Info != null;
    public bool HasGain => !IsEmpty && !string.IsNullOrEmpty(GainText);
}

/// <summary>方案卡里的一行装备（武器 / 五件防具 / 护石），右侧带该装备的孔位条。</summary>
public sealed class EquipRow
{
    public string PartLabel { get; init; } = "";
    public string Name { get; init; } = "";
    public string IconKind { get; init; } = "armors";
    public string IconName { get; init; } = "";
    public BitmapSource? IconImage { get; init; }
    public IReadOnlyList<EquipSlotBar> Slots { get; init; } = Array.Empty<EquipSlotBar>();
    public bool HasSlots => Slots.Count > 0;
    public string ToolTipText { get; init; } = "";
    public ArmorPieceDto? Piece { get; init; }
    public WeaponDto? Weapon { get; init; }
    public CharmDto? Charm { get; init; }
    public bool CanOpen => Piece != null || Weapon != null || Charm != null;
}

/// <summary>技能条上的一个等级方格。</summary>
public sealed class PipDot
{
    public bool Filled { get; init; }
}

/// <summary>方案卡里的一行技能（仿游戏状态页：图标 + 技能名 + 等级格 + 等级 N）。</summary>
public sealed class SkillRow
{
    public string Name { get; init; } = "";
    public string Initial { get; init; } = "";
    public Brush IconBrush { get; init; } = Brushes.Gray;
    public int Level { get; init; }
    public int MaxLevel { get; init; } = 1;
    public int Target { get; init; }
    public bool Met { get; init; } = true;
    public bool IsGoal { get; init; }
    public bool IsSetBonus { get; init; }
    public string LevelText { get; init; } = "";
    public string TipText { get; init; } = "";
    public IReadOnlyList<PipDot> Pips { get; init; } = Array.Empty<PipDot>();
}

/// <summary>方案卡里的一个技能徽章。</summary>
public sealed class SkillPill
{
    public string Text { get; init; } = "";
    /// <summary>true = 这一项目标最终达成（绿）。</summary>
    public bool Met { get; init; }
    /// <summary>true = 套装技能（徽章换个颜色区分）。</summary>
    public bool IsSetBonus { get; init; }
    /// <summary>true = 放在「未达成」组里，标红。</summary>
    public bool Miss { get; init; }
}

/// <summary>一套方案在界面上的一行卡片。</summary>
public sealed class LoadoutCard
{
    public string RankText { get; init; } = "";
    /// <summary>结果区卡片显示「保存方案」；已存方案库里的预览卡不需要再保存一次。</summary>
    public bool ShowSaveButton { get; init; } = true;
    public string BadgeText { get; init; } = "";
    /// <summary>备选方案标签（如「低槽位浪费」）；普通方案为空。</summary>
    public string AltTag { get; init; } = "";
    public bool HasAltTag => !string.IsNullOrEmpty(AltTag);
    public bool FullyMet { get; init; }
    /// <summary>最优先目标是否达成（未全达成时用来区分「差在哪一层」）。</summary>
    public bool TopMet { get; init; }
    public string MetaText { get; init; } = "";
    public string CharmText { get; init; } = "";
    public string WeaponName { get; init; } = "";
    /// <summary>护石本名；空/「—」= 无护石。</summary>
    public string CharmName { get; init; } = "—";
    public IReadOnlyList<PieceRow> Pieces { get; init; } = Array.Empty<PieceRow>();
    public IReadOnlyList<DecoLine> Decos { get; init; } = Array.Empty<DecoLine>();

    /// <summary>游戏装备栏式展示：武器 / 五件防具 / 护石，每行右侧挂该装备的孔位与珠子。</summary>
    public IReadOnlyList<EquipRow> EquipRows { get; init; } = Array.Empty<EquipRow>();
    public bool HasEquipRows => EquipRows.Count > 0;

    /// <summary>游戏状态页式展示：图标 + 技能名 + 等级格 + 等级 N。</summary>
    public IReadOnlyList<SkillRow> SkillRows { get; init; } = Array.Empty<SkillRow>();
    public bool HasSkillRows => SkillRows.Count > 0;

    /// <summary>装备侧（防具 + 护石 + 武器 + 套装技能）提供的技能，如「看破 Lv4」。</summary>
    public IReadOnlyList<SkillPill> GearPills { get; init; } = Array.Empty<SkillPill>();

    /// <summary>珠子补上的技能，如「看破 +3」。</summary>
    public IReadOnlyList<SkillPill> DecoPills { get; init; } = Array.Empty<SkillPill>();

    /// <summary>最终没达成的目标（和来源无关，单独列出来才不会被当成已经凑齐）。</summary>
    public IReadOnlyList<SkillPill> MissPills { get; init; } = Array.Empty<SkillPill>();

    /// <summary>「加分」档：有了算白赚，没有也不影响合格性，所以单独一组、灰着显示。</summary>
    public IReadOnlyList<SkillPill> ExtraPills { get; init; } = Array.Empty<SkillPill>();

    public bool HasGearPills => GearPills.Count > 0;
    public bool HasDecoPills => DecoPills.Count > 0;
    public bool HasMissPills => MissPills.Count > 0;
    public bool HasExtraPills => ExtraPills.Count > 0;

    public bool HasDecos => Decos.Count > 0;
    public string DecoSummary => Decos.Count == 0 ? "不放珠子" : $"珠子 {Decos.Count} 颗";

    /// <summary>触发的套装技能，一行文字；没有则空。</summary>
    public string BonusText { get; init; } = "";
    public bool HasBonus => !string.IsNullOrEmpty(BonusText);

    /// <summary>孔位占用：全是几级的孔。</summary>
    public string SlotText { get; init; } = "";
    /// <summary>空孔位说明，如「空 4级×1、2级×2（已用 1 / 共 6 个）」。</summary>
    public string EmptySlotText { get; init; } = "";
    /// <summary>true = 还有空孔，界面上要提示一下。</summary>
    public bool HasEmptySlot { get; init; }

    /// <summary>这套方案靠装备凑还是靠珠子凑，如「装备 13 级 / 珠子 0 级」。</summary>
    public string SourceText { get; init; } = "";
    public bool HasSource => !string.IsNullOrEmpty(SourceText);

    /// <summary>上限解锁（极意）说明，一行一项；空 = 这套方案没涉及极意目标。</summary>
    public string CapText { get; init; } = "";
    public bool HasCap => !string.IsNullOrEmpty(CapText);
}

/// <summary>已存方案库弹窗里的一条：外层存显示名/时间，内层复用结果区完整方案卡。</summary>
public sealed class SavedBuildPreview
{
    public SavedBuild Build { get; init; } = new();
    public LoadoutCard Card { get; init; } = new();
}

/// <summary>
/// 配装计算页。左侧是目标条件（技能 / 武器 / 护石 / 珠子约束），右侧是求解结果卡片。
/// 求解本身在后台线程跑，界面只负责收结果。
/// </summary>
public sealed class LoadoutViewModel : INotifyPropertyChanged
{
    /// <summary>目标技能上限，和求解器保持一致（4 bit × 16 项 = 一个 long）。</summary>
    public const int MaxGoals = 16;

    public event PropertyChangedEventHandler? PropertyChanged;

    private MhwSaveFile? _save;
    private int _slotNumber = -1;
    private string _ownerText = "未选择角色";

    // ───────── 目标技能 ─────────
    public ObservableCollection<SkillPick> SkillPicks { get; } = new();
    public ObservableCollection<GoalRow> Goals { get; } = new();

    private string _skillQuery = "";
    public string SkillQuery
    {
        get => _skillQuery;
        set
        {
            if (_skillQuery == value) return;
            _skillQuery = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SkillQueryEmpty));
            RefreshSkillPicks();
        }
    }
    public bool SkillQueryEmpty => string.IsNullOrEmpty(_skillQuery);

    // 搜索结果浮层是否展开：有候选就弹出来，选中后收起
    private bool _skillPickOpen;
    public bool SkillPickOpen
    {
        get => _skillPickOpen;
        set
        {
            if (_skillPickOpen == value) return;
            _skillPickOpen = value;
            OnPropertyChanged();
        }
    }

    /// <summary>输入框重新拿到焦点时再把浮层弹出来（浮层不占用布局，点外面会自动收起）。</summary>
    public void OpenSkillPicks()
    {
        if (SkillPicks.Count > 0) SkillPickOpen = true;
    }

    // ───────── 武器：类型 → 衍生 → 具体武器，三级下拉 ─────────
    private WeaponTreeIndex? _weaponTrees;

    public ObservableCollection<WeaponTypeOption> WeaponTypeOptions { get; } = new();
    public ObservableCollection<WeaponTreeOption> WeaponTreeOptions { get; } = new();
    public ObservableCollection<WeaponItemOption> WeaponItemOptions { get; } = new();

    private WeaponTypeOption? _weaponTypeSel;
    /// <summary>一级：武器类型。换类型会重建二、三级（三级清空，武器不动直到重新选）。</summary>
    public WeaponTypeOption? WeaponTypeSelected
    {
        get => _weaponTypeSel;
        set
        {
            if (ReferenceEquals(_weaponTypeSel, value)) return;
            _weaponTypeSel = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(WeaponTypeEmpty));
            RebuildWeaponTrees();
        }
    }

    /// <summary>还没选类型（一级下拉空白，用一句占位提示）。</summary>
    public bool WeaponTypeEmpty => _weaponTypeSel == null;

    private WeaponTreeOption? _weaponTreeSel;
    /// <summary>二级：衍生线。换衍生会重建三级。</summary>
    public WeaponTreeOption? WeaponTreeSelected
    {
        get => _weaponTreeSel;
        set
        {
            if (ReferenceEquals(_weaponTreeSel, value)) return;
            _weaponTreeSel = value;
            OnPropertyChanged();
            RebuildWeaponItems();
        }
    }

    private WeaponItemOption? _weaponItemSel;
    /// <summary>三级：具体武器。选中即确定为这把（下拉被重建而清空时不动已选武器）。</summary>
    public WeaponItemOption? WeaponItemSelected
    {
        get => _weaponItemSel;
        set
        {
            if (ReferenceEquals(_weaponItemSel, value)) return;
            _weaponItemSel = value;
            OnPropertyChanged();
            if (value?.Weapon != null) ApplyWeapon(value.Weapon);
        }
    }

    /// <summary>没选类型时二级下拉是空的，界面上要置灰。</summary>
    public bool IsWeaponTreeEnabled => WeaponTreeOptions.Count > 0;
    public bool IsWeaponItemEnabled => WeaponItemOptions.Count > 0;

    /// <summary>空下拉上盖一句「先选类型」之类的提示（下拉本身灰着点不开）。</summary>
    public bool WeaponTreeEmpty => WeaponTreeOptions.Count == 0;
    public bool WeaponItemEmpty => WeaponItemOptions.Count == 0;

    private string _weaponName = "";
    public string WeaponName
    {
        get => _weaponName;
        private set
        {
            if (_weaponName == value) return;
            _weaponName = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(WeaponText));
            OnPropertyChanged(nameof(HasWeapon));
        }
    }
    public string WeaponText => string.IsNullOrEmpty(_weaponName)
        ? "未指定 · 不计武器槽位"
        : _weaponName + " · " + (_weaponSlotText.Length > 0 ? "槽 " + _weaponSlotText : "无槽");
    public bool HasWeapon => !string.IsNullOrEmpty(_weaponName);
    private string _weaponSlotText = "";

    // ───────── 护石 ─────────
    public ObservableCollection<CharmPick> CharmPicks { get; } = new();

    private string _charmQuery = "";
    public string CharmQuery
    {
        get => _charmQuery;
        set
        {
            if (_charmQuery == value) return;
            _charmQuery = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CharmQueryEmpty));
            RefreshCharmPicks();
        }
    }
    public bool CharmQueryEmpty => string.IsNullOrEmpty(_charmQuery);

    private bool _charmPickOpen;
    public bool CharmPickOpen
    {
        get => _charmPickOpen;
        set
        {
            if (_charmPickOpen == value) return;
            _charmPickOpen = value;
            OnPropertyChanged();
        }
    }
    public void OpenCharmPicks()
    {
        if (CharmPicks.Count > 0) CharmPickOpen = true;
    }

    private string _charmName = "";
    public string CharmName
    {
        get => _charmName;
        private set
        {
            if (_charmName == value) return;
            _charmName = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CharmText));
            OnPropertyChanged(nameof(HasCharm));
        }
    }
    public string CharmText => string.IsNullOrEmpty(_charmName) ? "自动（按目标择优）" : _charmName;
    public bool HasCharm => !string.IsNullOrEmpty(_charmName);

    // ───────── 排除词条 ─────────
    /// <summary>候选列表（搜出来的技能，点一下加进排除表）。</summary>
    public ObservableCollection<SkillPick> ExcludePicks { get; } = new();
    /// <summary>已排除的技能名。</summary>
    public ObservableCollection<ExcludeRow> Excludes { get; } = new();

    private string _excludeQuery = "";
    public string ExcludeQuery
    {
        get => _excludeQuery;
        set
        {
            if (_excludeQuery == value) return;
            _excludeQuery = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ExcludeQueryEmpty));
            RefreshExcludePicks();
        }
    }
    public bool ExcludeQueryEmpty => string.IsNullOrEmpty(_excludeQuery);

    private bool _excludePickOpen;
    public bool ExcludePickOpen
    {
        get => _excludePickOpen;
        set
        {
            if (_excludePickOpen == value) return;
            _excludePickOpen = value;
            OnPropertyChanged();
        }
    }
    public void OpenExcludePicks()
    {
        if (ExcludePicks.Count > 0) ExcludePickOpen = true;
    }

    public bool HasExcludes => Excludes.Count > 0;
    public string ExcludeHint => Excludes.Count == 0
        ? "留空 = 不排除任何词条"
        : $"已排除 {Excludes.Count} 项：带这些技能的防具、珠子、护石都不会被选";

    public void AddExclude(SkillPick pick)
    {
        if (pick == null) return;
        if (Excludes.Any(e => e.Name == pick.Name)) return;
        if (Goals.Any(g => g.Name == pick.Name)) return;      // 已经是目标的不能又排除
        Excludes.Add(new ExcludeRow { Name = pick.Name });
        OnPropertyChanged(nameof(HasExcludes));
        OnPropertyChanged(nameof(ExcludeHint));
        ExcludeQuery = "";                                    // 收掉浮层，接着搜下一个
    }

    public void RemoveExclude(ExcludeRow row)
    {
        if (row == null) return;
        Excludes.Remove(row);
        OnPropertyChanged(nameof(HasExcludes));
        OnPropertyChanged(nameof(ExcludeHint));
        RefreshExcludePicks();
    }

    /// <summary>从文本批量设排除项（逗号/顿号分隔），供启动参数与快捷操作使用。</summary>
    public void SetExcludesFromText(string text)
    {
        Excludes.Clear();
        foreach (var raw in (text ?? "").Split(new[] { ',', '，', '、', ';', '；' },
                                              StringSplitOptions.RemoveEmptyEntries))
        {
            string name = raw.Trim();
            if (name.Length == 0) continue;
            if (Excludes.Any(e => e.Name == name)) continue;
            Excludes.Add(new ExcludeRow { Name = name });
        }
        OnPropertyChanged(nameof(HasExcludes));
        OnPropertyChanged(nameof(ExcludeHint));
        RefreshExcludePicks();
    }

    private void RefreshExcludePicks()
    {
        var db = MhwDatabase.Current;
        string q = _excludeQuery.Trim();

        ExcludePicks.Clear();
        if (q.Length == 0)
        {
            ExcludePickOpen = false;
            return;                                            // 不输入就不铺 200 个技能
        }

        var bonusNames = db.SetBonusByName;
        var pop = Popularity();
        var hit = db.Skills
                    .Where(s => s.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                             || s.Slug.Contains(q, StringComparison.OrdinalIgnoreCase)
                             || s.Desc.Contains(q, StringComparison.OrdinalIgnoreCase))
                    .Where(s => !Excludes.Any(e => e.Name == s.Name))
                    .Where(s => !Goals.Any(g => g.Name == s.Name))
                    .OrderByDescending(s => s.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 3
                                          : s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ? 2 : 1)
                    .ThenByDescending(s => bonusNames.ContainsKey(s.Name))
                    .ThenByDescending(s => pop.GetValueOrDefault(s.Name))
                    .ThenBy(s => s.Id)
                    .Take(30);
        foreach (var s in hit)
            ExcludePicks.Add(new SkillPick { Name = s.Name, MaxLevel = Math.Max(1, s.MaxLevel), Desc = s.Desc });
        ExcludePickOpen = ExcludePicks.Count > 0;
    }

    // ───────── 排除装备（票券装备一时做不出来、就是不想穿某件） ─────────
    /// <summary>候选列表（搜出来的防具 / 护石，点一下加进排除表）。</summary>
    public ObservableCollection<EquipPickRow> EquipExcludePicks { get; } = new();
    /// <summary>已排除的装备名。</summary>
    public ObservableCollection<ExcludeRow> EquipExcludes { get; } = new();

    private string _equipExcludeQuery = "";
    public string EquipExcludeQuery
    {
        get => _equipExcludeQuery;
        set
        {
            if (_equipExcludeQuery == value) return;
            _equipExcludeQuery = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(EquipExcludeQueryEmpty));
            RefreshEquipExcludePicks();
        }
    }
    public bool EquipExcludeQueryEmpty => string.IsNullOrEmpty(_equipExcludeQuery);

    private bool _equipExcludePickOpen;
    public bool EquipExcludePickOpen
    {
        get => _equipExcludePickOpen;
        set
        {
            if (_equipExcludePickOpen == value) return;
            _equipExcludePickOpen = value;
            OnPropertyChanged();
        }
    }
    public void OpenEquipExcludePicks()
    {
        if (EquipExcludePicks.Count > 0) EquipExcludePickOpen = true;
    }
    public bool HasEquipExcludes => EquipExcludes.Count > 0;

    public void AddEquipExclude(EquipPickRow pick)
    {
        if (pick == null || string.IsNullOrEmpty(pick.Name)) return;
        if (EquipExcludes.Any(e => e.Name == pick.Name)) return;
        EquipExcludes.Add(new ExcludeRow { Name = pick.Name });
        OnPropertyChanged(nameof(HasEquipExcludes));
        EquipExcludeQuery = "";                               // 收掉浮层，接着搜下一个
    }

    public void RemoveEquipExclude(ExcludeRow row)
    {
        if (row == null) return;
        EquipExcludes.Remove(row);
        OnPropertyChanged(nameof(HasEquipExcludes));
        RefreshEquipExcludePicks();
    }

    /// <summary>从文本批量设排除装备（逗号/顿号分隔），供预设载入使用。</summary>
    public void SetEquipExcludesFromText(string text)
    {
        EquipExcludes.Clear();
        foreach (var raw in (text ?? "").Split(new[] { ',', '，', '、', ';', '；' },
                                              StringSplitOptions.RemoveEmptyEntries))
        {
            string name = raw.Trim();
            if (name.Length == 0) continue;
            if (EquipExcludes.Any(e => e.Name == name)) continue;
            EquipExcludes.Add(new ExcludeRow { Name = name });
        }
        OnPropertyChanged(nameof(HasEquipExcludes));
        RefreshEquipExcludePicks();
    }

    private void RefreshEquipExcludePicks()
    {
        var db = MhwDatabase.Current;
        string q = _equipExcludeQuery.Trim();

        EquipExcludePicks.Clear();
        if (q.Length == 0)
        {
            EquipExcludePickOpen = false;
            return;                                            // 不输入就不铺 2000 件防具
        }

        var rows = new List<EquipPickRow>();

        foreach (var p in db.AllArmorPieces)
        {
            if (!p.Name.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            if (EquipExcludes.Any(e => e.Name == p.Name)) continue;
            rows.Add(new EquipPickRow { Name = p.Name, SubText = $"{p.PartCn} · R{p.Rarity}" });
        }

        foreach (var c in db.Charms)
        {
            if (!c.Name.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            if (EquipExcludes.Any(e => e.Name == c.Name)) continue;
            rows.Add(new EquipPickRow { Name = c.Name, SubText = $"护石 · R{c.Rarity}" });
        }

        foreach (var r in rows
                     .OrderBy(r => r.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                     .ThenBy(r => r.Name.Length)
                     .ThenBy(r => r.Name, StringComparer.Ordinal)
                     .Take(30))
            EquipExcludePicks.Add(r);
        EquipExcludePickOpen = EquipExcludePicks.Count > 0;
    }

    // ───────── 约束 ─────────
    private bool _useOwnedDecos = true;
    public bool UseOwnedDecos { get => _useOwnedDecos; set => Set(ref _useOwnedDecos, value); }

    /// <summary>是否把本次配装计算的关键信息写进程序目录 logs 下的详细日志；设置持久化在 settings.json，默认开启。</summary>
    public bool DetailedLogEnabled
    {
        get => AppSettingsStore.DetailedLogEnabled;
        set
        {
            if (AppSettingsStore.DetailedLogEnabled == value) return;
            AppSettingsStore.DetailedLogEnabled = value;
            OnPropertyChanged();
        }
    }

    /// <summary>可用装备的口径：按存档解锁（读加工屋位图）/ 按稀有度上限 / 不限。</summary>
    public ObservableCollection<RarityPick> RarityPicks { get; } = new()
    {
        new RarityPick { Value = 12, Text = "按存档解锁（读加工屋位图）", UnlockedOnly = true },
        new RarityPick { Value = 12, Text = "不限（已通关 / 不想限制）" },
        new RarityPick { Value = 11, Text = "最高 R11" },
        new RarityPick { Value = 10, Text = "最高 R10" },
        new RarityPick { Value = 9,  Text = "最高 R9" },
        new RarityPick { Value = 8,  Text = "最高 R8" },
        new RarityPick { Value = 7,  Text = "最高 R7" },
        new RarityPick { Value = 6,  Text = "最高 R6" },
        new RarityPick { Value = 5,  Text = "最高 R5" },
    };

    private RarityPick _rarityPick = null!;
    public RarityPick SelectedRarity
    {
        get => _rarityPick;
        set
        {
            if (value == null) return;
            bool wasUnlockedOnly = UseUnlockedOnly;
            _rarityPick = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(AvailableLine));
            // 武器下拉里的「未解锁」标记跟着这个口径走
            if (wasUnlockedOnly != UseUnlockedOnly) RebuildWeaponItems();
        }
    }

    /// <summary>防具口径。按存档解锁时不靠稀有度截断，改由位图白名单接管。</summary>
    public int SelectedRarityValue => UseUnlockedOnly ? 12 : (_rarityPick?.Value ?? 12);

    /// <summary>护石口径：位图里没有护石，按角色进度估稀有度上界；即使用户把防具设成「不限」，护石也不越级。</summary>
    public int CharmRarityCap
    {
        get
        {
            if (CurrentSlot() == null) return SelectedRarityValue;
            int progress = EstimateRarityCap();
            return UseUnlockedOnly ? progress : Math.Min(SelectedRarityValue, progress);
        }
    }

    /// <summary>当前口径是不是「按存档解锁」。</summary>
    public bool UseUnlockedOnly => _rarityPick?.UnlockedOnly == true;

    /// <summary>当前角色的加工屋解锁集合（换角色 / 换存档要重算，见 SetContext）。</summary>
    private UnlockedGear? _unlockedGear;
    private int _unlockedGearSlot = -2;

    private UnlockedGear? UnlockedOf(CharacterSlot? slot)
    {
        if (slot == null) return null;
        if (_unlockedGear != null && _unlockedGearSlot == slot.SlotNumber) return _unlockedGear;
        _unlockedGear = UnlockedGear.From(slot);
        _unlockedGearSlot = slot.SlotNumber;
        return _unlockedGear;
    }

    /// <summary>
    /// 护石的进度估算：按 MR（没进冰原就按 HR）推一个稀有度上界。
    /// 加工屋位图只覆盖武器和防具，护石没有位图，只能这样估。
    /// </summary>
    private int EstimateRarityCap()
    {
        if (CurrentSlot() is not { } slot) return 12;
        uint mr = slot.MasterRank, hr = slot.HunterRank;
        if (mr >= 100) return 12;
        if (mr >= 50) return 11;
        if (mr >= 7) return 10;
        if (mr >= 1) return 9;
        if (hr >= 100) return 7;
        if (hr >= 16) return 6;
        return 5;
    }

    /// <summary>配装取向：装备优先 / 珠子优先。</summary>
    public ObservableCollection<LoadoutModePick> ModePicks { get; } = new()
    {
        new LoadoutModePick
        {
            Value = LoadoutMode.GearFirst,
            Text = "装备优先",
            Hint = "让防具自带技能去凑目标，珠子只补差额 —— 省珠子、孔位留得多",
        },
        new LoadoutModePick
        {
            Value = LoadoutMode.DecoFirst,
            Text = "珠子优先",
            Hint = "挑孔够用、自带词条也尽量对口的件，技能主要靠库存珠子凑 —— 装备还没做出来也能先配",
        },
    };

    private LoadoutModePick _modePick = null!;
    public LoadoutModePick SelectedMode
    {
        get => _modePick;
        set
        {
            if (value == null) return;
            _modePick = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ModeHint));
        }
    }
    public LoadoutMode ModeValue => _modePick?.Value ?? LoadoutMode.GearFirst;
    public string ModeHint => _modePick?.Hint ?? "";

    // ───────── 结果 ─────────
    public ObservableCollection<LoadoutCard> Results { get; } = new();

    private string _summaryText = "加目标技能后点「开始计算」";
    public string SummaryText { get => _summaryText; private set => Set(ref _summaryText, value); }

    private string _ownerLine = "还没选存档 —— 点右侧「更换角色」";
    public string OwnerLine { get => _ownerLine; private set => Set(ref _ownerLine, value); }

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            Set(ref _isBusy, value);
            OnPropertyChanged(nameof(CanSolve));
        }
    }

    /// <summary>计算中把「开始计算」按钮压住，避免重复触发。</summary>
    public bool CanSolve => !_isBusy;

    /// <summary>加载动画下面那行小字：已用时 / 已搜索组合 / 已找到方案。</summary>
    private string _loadingText = "正在搜索配装…";
    public string LoadingText { get => _loadingText; private set => Set(ref _loadingText, value); }

    private volatile bool _cancelSolve;

    private bool _hasResults;
    public bool HasResults { get => _hasResults; private set => Set(ref _hasResults, value); }

    public bool ShowEmptyState => !HasResults && !IsBusy;

    /// <summary>
    /// 存档刷新过（库存 / 解锁可能都变了）：旧方案是按老数据算的，别让它留在界面上误导人。
    /// 结果区留一行说明，用户重新点「开始计算」即可。
    /// </summary>
    public void InvalidateResults(string why)
    {
        if (Results.Count > 0)
        {
            Results.Clear();
            HasResults = false;
        }
        SummaryText = why;
    }

    public LoadoutViewModel()
    {
        _rarityPick = RarityPicks[0];
        _modePick = ModePicks[0];
        RefreshSkillPicks();
        InitWeaponPickers();
        RefreshCharmPicks();

        // 上次存的配置与方案：开机就有，不用重新配
        foreach (var p in _store.Presets) Presets.Add(p);
        foreach (var b in _store.Builds) Builds.Add(b);

        // 开机不自动套用某条配置：条件区保持空白，点「载入配置」才应用
        // （Presets 只填进配置库列表，SelectedPreset 保持 null）
    }

    // ═════════ 上下文 ═════════

    /// <summary>存档或角色槽变化时刷新（谁在用、珠子有多少）。</summary>
    public void SetContext(MhwSaveFile? save, int slotNumber)
    {
        // 换存档 / 换角色：加工屋解锁集合要重读
        _unlockedGear = null;
        _unlockedGearSlot = -2;

        _save = save;
        _slotNumber = slotNumber;

        var slot = CurrentSlot();
        if (slot == null)
        {
            _ownerText = "未选择角色";
            OwnerLine = "还没选存档 —— 点右侧「更换角色」";
            OnPropertyChanged(nameof(AvailableLine));
            return;
        }

        _ownerText = slot.DisplayName;
        int kinds = slot.Box.Decorations.Count;
        int total = slot.Box.TotalDecorationCount;
        OwnerLine = UseOwnedDecos
            ? $"「{slot.DisplayName}」珠子 {kinds} 种 / {total} 颗"
            : $"「{slot.DisplayName}」的珠子不参与（当前按不限库存算）";
        // 换了角色 = 换了进度，状态行要重算
        OnPropertyChanged(nameof(AvailableLine));

        // 下拉要跟着重建，但「已经选好的那把武器」得留在原地 —— 刷新存档不该把武器清掉
        if (!string.IsNullOrEmpty(_weaponName)) SelectWeapon(_weaponName);
        else RebuildWeaponItems();
    }

    private CharacterSlot? CurrentSlot()
    {
        if (_save == null || _slotNumber < 0) return null;
        return _save.Slots.FirstOrDefault(s => s.SlotNumber == _slotNumber && !s.IsEmpty);
    }


    /// <summary>「可用装备」下拉旁边那行状态：让人一眼看到现在能用的范围有多大。</summary>
    public string AvailableLine
    {
        get
        {
            if (!UseUnlockedOnly)
                return CurrentSlot() == null ? "" : $"护石自动按进度限制在 R{CharmRarityCap}（手动指定护石不受此限）";
            if (CurrentSlot() is not { } slot) return "按存档解锁：先在右上角选一个角色";

            var gear = UnlockedOf(slot);
            if (gear == null || gear.ArmorBitCount == 0)
                return $"这台存档读不到加工屋位图（旧格式存档）· 护石按进度上限 R{CharmRarityCap}";

            string miss = gear.ArmorUnmapped > 0 ? $"（{gear.ArmorUnmapped} 位我们库没有条目）" : "";
            string layered = gear.ArmorLayeredBits > 0 ? $" · 另有 {gear.ArmorLayeredBits} 位是幻化外观" : "";
            return $"「{slot.DisplayName}」加工屋已解锁：防具 {gear.ArmorNames.Count} 件 / 武器 {gear.WeaponNames.Count} 把{miss}{layered} · 护石按进度上限 R{CharmRarityCap}";
        }
    }

    /// <summary>诊断「按存档解锁」的判定过程（写 _unlock.txt 用）。</summary>
    public string DiagnoseUnlocked()
    {
        var sb = new System.Text.StringBuilder();
        var slot = CurrentSlot();
        if (slot == null) return "没有选中角色";
        var db = MhwDatabase.Current;
        var names = CraftableFilter.ItemNames;
        var stock = CraftableFilter.StockOf(slot.Box);

        // ── 加工屋位图：现在「已解锁」的权威来源 ──
        sb.AppendLine("══ 加工屋位图（2025 版存档 0x1A4394 / 2384B）══");
        var map = UnlockMap.Current;
        sb.AppendLine($"映射表：{map.Error switch { "" => "已加载", _ => map.Error }} · 防具条目 {map.ArmorEntryCount} / 武器条目 {map.WeaponEntryCount}");
        var u = slot.Unlocks;
        sb.AppendLine("防具位置位数：" + string.Join("  ",
            Enumerable.Range(0, u.Armor.Count).Select(i => $"{SmithyUnlocks.ArmorPartNames[i]} {u.Armor[i].Count}")));
        sb.AppendLine("武器类型位数：" + string.Join("  ",
            Enumerable.Range(0, u.Weapons.Count).Where(i => u.Weapons[i].Count > 0)
                .Select(i => $"{SmithyUnlocks.WeaponTypeNames[i]} {u.Weapons[i].Count}")));

        var gear = UnlockedOf(slot);
        if (gear == null || gear.ArmorBitCount + gear.WeaponBitCount == 0)
        {
            sb.AppendLine("位图全空：这台存档不是 2025 格式（或该槽为空），按存档解锁会退回到按进度估");
        }
        else
        {
            sb.AppendLine($"置位 {gear.ArmorBitCount} 个防具 / {gear.WeaponBitCount} 把武器；" +
                          $"映射到自建库 {gear.ArmorNames.Count} 件 / {gear.WeaponNames.Count} 把；" +
                          $"未映射 {gear.ArmorUnmapped} / {gear.WeaponUnmapped}；幻化位 {gear.ArmorLayeredBits}");
            var mine = db.AllArmorPieces.Where(p => gear.ArmorNames.Contains(p.Name)).ToList();
            sb.AppendLine("已解锁防具稀有度：" + string.Join("  ",
                mine.GroupBy(p => p.Rarity).OrderBy(g => g.Key).Select(g => $"R{g.Key}:{g.Count()}")));
            foreach (var part in new[] { "head", "chest", "arms", "waist", "legs" })
                sb.AppendLine($"  {part} 已解锁 {mine.Count(p => p.Part == part)} / 全库 {db.AllArmorPieces.Count(p => p.Part == part)}");
            sb.AppendLine("最高稀有度 8 件：" +
                string.Join("、", mine.OrderByDescending(p => p.Rarity).Take(8).Select(p => $"{p.Name} R{p.Rarity}")));
            sb.AppendLine("最高稀有度武器 5 把：" +
                string.Join("、", db.Weapons.Where(w => gear.WeaponNames.Contains(w.Name))
                    .OrderByDescending(w => w.Rarity).Take(5).Select(w => $"{w.Name} R{w.Rarity}")));
        }
        sb.AppendLine();

        // ── 素材箱口径（旧逻辑，留着对照）──
        sb.AppendLine("══ 素材箱口径（对照）══");
        int withQty = slot.Box.Materials.Count(m => m.Quantity > 0);
        int zeroQty = slot.Box.Materials.Count(m => m.Quantity == 0 && m.ItemId != 0);
        int unmapped = slot.Box.Materials.Count(m => m.Quantity > 0 && !names.ContainsKey((int)m.ItemId));
        sb.AppendLine($"素材箱槽位 {slot.Box.Materials.Count}：有量 {withQty}，零量但有 id {zeroQty}");
        sb.AppendLine("零量槽位里有名字的样例：" + string.Join("、",
            slot.Box.Materials.Where(m => m.Quantity == 0 && names.ContainsKey((int)m.ItemId))
                .Select(m => names[(int)m.ItemId]).Take(30)));
        sb.AppendLine($"道具名映射 {names.Count} 条；素材箱有条目 {withQty} 种，其中无名字 {unmapped} 种");
        sb.AppendLine("库存名字(前 60)：" + string.Join("、", stock.Keys.Take(60)));

        var armor = CraftableFilter.ArmorNames(db, stock);
        var charms = CraftableFilter.CharmNames(db, stock);
        sb.AppendLine($"可做防具 {armor.Count} 件 / 总 {db.AllArmorPieces.Count}；可做护石 {charms.Count} 个 / 总 {db.Charms.Count}");
        foreach (var part in new[] { "head", "chest", "arms", "waist", "legs" })
        {
            int total = db.AllArmorPieces.Count(p => p.Part == part);
            int ok = db.AllArmorPieces.Count(p => p.Part == part && armor.Contains(p.Name));
            sb.AppendLine($"  {part}: {ok}/{total}");
        }

        // 抽几件看得懂的：旅人系列 / 上位常见的锁子甲
        foreach (var p in db.AllArmorPieces.Where(p => p.Name.Contains("旅人") || p.Name.Contains("锁子甲")).Take(4))
        {
            sb.AppendLine($"抽查 {p.Name} R{p.Rarity}：" + string.Join("、",
                p.Materials.Select(m => $"{m.Name}x{m.Qty}(有{stock.GetValueOrDefault(m.Name)})")));
        }
        foreach (var c in db.Charms.Take(3))
        {
            sb.AppendLine($"护石 {c.Name} R{c.Rarity}：材料 " +
                (c.Materials.Count == 0 ? "(空)" : string.Join("、", c.Materials.Select(m => $"{m.Name}x{m.Qty}(有{stock.GetValueOrDefault(m.Name)})"))) +
                "；解锁素材 " + string.Join("、", c.UnlockMaterials));
        }
        return sb.ToString();
    }

    // ═════════ 技能 ═════════

    private void RefreshSkillPicks()
    {
        var db = MhwDatabase.Current;
        string q = _skillQuery.Trim();

        SkillPicks.Clear();
        // 不输入关键词就不铺 200 个技能，卡片留着搜索框即可
        if (q.Length == 0)
        {
            SkillPickOpen = false;
            return;
        }

        var bonusNames = db.SetBonusByName;

        var pop = Popularity();
        // 名字命中优先于描述命中：先按「名字开头 → 名字包含 → 只有描述里有」排，再按常见程度
        var hit = db.Skills.Where(s => s.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                                    || s.Slug.Contains(q, StringComparison.OrdinalIgnoreCase)
                                    || s.Desc.Contains(q, StringComparison.OrdinalIgnoreCase))
                           // 没有套装来源的系列词条（如蓄电池、新世界）不能当目标技能选
                           .Where(s => !s.IsSeries || bonusNames.ContainsKey(s.Name))
                           .OrderByDescending(s => s.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 3
                                                 : s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ? 2 : 1)
                           .ThenByDescending(s => bonusNames.ContainsKey(s.Name))
                           .ThenByDescending(s => pop.GetValueOrDefault(s.Name))
                           .ThenBy(s => s.Id)
                           .Take(30);
        var seenSetNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in hit)
        {
            int max = Math.Max(1, s.MaxLevel);
            bool isSet = bonusNames.TryGetValue(s.Name, out var bto);
            // 套装技能的可选等级只有它的档位（3 件→Lv1、4 件→Lv2），不是技能表的 maxLevel
            if (isSet)
            {
                if (bto!.Ranks.Count > 0) max = Math.Max(1, bto.Ranks.Max(r => r.Level));
                // 分页词库可能有两个同名系列词条（如下位/上位的「风漂龙之恩宠」），按名字只展示一条，并统一用 SetBonusByName 选中的那套数据
                if (!seenSetNames.Add(s.Name)) continue;
            }
            SkillPicks.Add(new SkillPick { Name = s.Name, MaxLevel = max, IsSetBonus = isSet, Desc = isSet ? bto!.DisplayDesc : s.Desc });
        }
        SkillPickOpen = SkillPicks.Count > 0;
    }

    private static Dictionary<string, int>? _popularity;

    private static Dictionary<string, string>? _partOf;

    /// <summary>珠子行只显示装在哪个部位（装备全名在上面的装备行已经列过了）。</summary>
    private static string PartLabelOf(string host)
    {
        if (string.IsNullOrEmpty(host)) return "";
        if (_partOf == null)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var p in MhwDatabase.Current.AllArmorPieces)
                map[p.Name] = p.PartCn;
            _partOf = map;
        }
        return _partOf.TryGetValue(host, out string? part) ? part : "武器";
    }

    /// <summary>防具名 → 防具资料。方案卡上的装备行点开详情要用（只建一次）。</summary>
    private static Dictionary<string, ArmorPieceDto>? _armorByName;

    private static ArmorPieceDto? FindPiece(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (_armorByName == null)
        {
            var map = new Dictionary<string, ArmorPieceDto>(StringComparer.Ordinal);
            foreach (var p in MhwDatabase.Current.AllArmorPieces)
                map[p.Name] = p;
            _armorByName = map;
        }
        return _armorByName.TryGetValue(name, out var hit) ? hit : null;
    }

    /// <summary>技能在防具件里出现的次数：用来把常用技能排在候选列表前面。</summary>
    private static Dictionary<string, int> Popularity()
    {
        if (_popularity != null) return _popularity;

        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var p in MhwDatabase.Current.AllArmorPieces)
            foreach (var s in p.Skills)
                map[s.Name] = map.TryGetValue(s.Name, out int v) ? v + 1 : 1;
        return _popularity = map;
    }

    public void AddGoal(SkillPick? pick)
    {
        if (pick == null) return;
        if (Goals.Any(g => g.Name == pick.Name))
        {
            SummaryText = $"「{pick.Name}」已经在目标里了";
            return;
        }
        if (Goals.Count >= MaxGoals)
        {
            SummaryText = $"最多 {MaxGoals} 个目标技能：先删一个再加";
            return;
        }
        // 套装技能靠件数触发，默认按最低档起步（想更高的档位自己加），
        // 普通技能保持「默认满级」的老习惯。
        int level = pick.IsSetBonus ? 1 : pick.MaxLevel;
        Goals.Add(new GoalRow
        {
            Name = pick.Name,
            MaxLevel = pick.MaxLevel,
            Level = level,
            IsSetBonus = pick.IsSetBonus,
        });
        Renumber();
        SummaryText = $"目标 {Goals.Count}/{MaxGoals}";
        SkillQuery = "";      // 收掉搜索结果浮层，方便接着搜下一个
    }

    public void RemoveGoal(GoalRow? row)
    {
        if (row == null) return;
        Goals.Remove(row);
        Renumber();
        SummaryText = $"目标 {Goals.Count}/{MaxGoals}";
    }

    /// <summary>切换某一项的要求（必须 / 尽量 / 加分），随后按要求重排整张列表。</summary>
    public void SetTier(GoalRow? row, GoalTier tier)
    {
        if (row == null || row.Tier == tier) return;
        row.Tier = tier;
        RegroupGoals();
        SummaryText = $"目标 {Goals.Count}/{MaxGoals}";
    }

    /// <summary>稳定重排：必须档 → 尽量档 → 加分档，档内保持原有先后。</summary>
    private void RegroupGoals()
    {
        var sorted = Goals.OrderBy(g => (int)g.Tier).ToList();
        bool changed = false;
        for (int i = 0; i < sorted.Count; i++)
            if (!ReferenceEquals(sorted[i], Goals[i])) { changed = true; break; }
        if (changed)
        {
            Goals.Clear();
            foreach (var g in sorted) Goals.Add(g);
        }
        Renumber();
    }

    private string TierSummary()
    {
        int must = Goals.Count(g => g.Tier == GoalTier.Must);
        int want = Goals.Count(g => g.Tier == GoalTier.Want);
        int bonus = Goals.Count(g => g.Tier == GoalTier.Bonus);
        var parts = new List<string>();
        if (must > 0) parts.Add($"必须 {must}");
        if (want > 0) parts.Add($"尽量 {want}");
        if (bonus > 0) parts.Add($"加分 {bonus}");
        return parts.Count == 0 ? "先加目标" : string.Join(" · ", parts);
    }

    /// <summary>调整优先级：往上挪一位 = 更优先。只在同一档内挪，跨档位要改档位本身。</summary>
    public void MoveGoal(GoalRow? row, int delta)
    {
        if (row == null) return;
        int i = Goals.IndexOf(row);
        int j = i + delta;
        if (i < 0 || j < 0 || j >= Goals.Count) return;
        if (Goals[j].Tier != row.Tier)
        {
            SummaryText = "只能在同一要求内调整先后；想提高重要性就换个要求";
            return;
        }
        Goals.Move(i, j);
        Renumber();
        SummaryText = $"优先级：{string.Join(" > ", Goals.Where(g => g.Tier == row.Tier).Select(g => g.Name))}";
    }

    /// <summary>把每一行的优先级序号重排成 1..n。</summary>
    private void Renumber()
    {
        for (int i = 0; i < Goals.Count; i++) Goals[i].Order = i + 1;
    }

    public void BumpGoal(GoalRow? row, int delta)
    {
        if (row == null) return;
        row.Level += delta;
    }

    /// <summary>按「技能:等级[:档位]」的写法一次性设好目标（命令行直达用）。
    /// 要求可写 必须/尽量/加分（加分也认），省略即「尽量」。</summary>
    public void SetGoalsFromText(string text)
    {
        var db = MhwDatabase.Current;
        var bonusNames = db.SetBonusByName;
        Goals.Clear();
        foreach (var part in text.Split(new[] { ',', '，', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split(new[] { ':', '：' }, StringSplitOptions.RemoveEmptyEntries);
            if (kv.Length < 2) continue;
            string name = kv[0].Trim();
            var skill = db.Skills.FirstOrDefault(s => s.Name == name);
            if (skill == null) continue;
            int max = Math.Max(1, skill.MaxLevel);
            bool isSet = bonusNames.TryGetValue(skill.Name, out var bto);
            if (isSet && bto!.Ranks.Count > 0) max = Math.Max(1, bto.Ranks.Max(r => r.Level));
            int lv = int.TryParse(kv[1].Trim(), out int v) ? Math.Clamp(v, 1, max) : max;
            var tier = kv.Length >= 3 ? ParseTier(kv[2].Trim()) : GoalTier.Want;
            Goals.Add(new GoalRow
            {
                Name = skill.Name,
                MaxLevel = max,
                Level = lv,
                Tier = tier,
                IsSetBonus = isSet,
            });
            if (Goals.Count >= MaxGoals) break;
        }
        RegroupGoals();
        SummaryText = $"目标 {Goals.Count}/{MaxGoals}";
    }

    private static GoalTier ParseTier(string s) => s switch
    {
        "必须" or "must" or "硬" => GoalTier.Must,
        "添头" or "加分" or "bonus" or "额外" => GoalTier.Bonus,
        _ => GoalTier.Want,
    };

    // ═════════ 武器 ═════════

    /// <summary>开机建一次衍生索引（3124 把武器回溯前置链，毫秒级）。</summary>
    private void InitWeaponPickers()
    {
        _weaponTrees = WeaponTrees.Build(MhwDatabase.Current.Weapons);

        WeaponTypeOptions.Clear();
        foreach (var t in _weaponTrees.Types)
            WeaponTypeOptions.Add(new WeaponTypeOption { Text = t, TypeCn = t });

        // 一级不预选：级联的第二级要靠它，替用户挑一个类型反而更容易选错
        _weaponTypeSel = null;
        OnPropertyChanged(nameof(WeaponTypeSelected));
        OnPropertyChanged(nameof(WeaponTypeEmpty));
        RebuildWeaponTrees();
    }

    private void RebuildWeaponTrees()
    {
        WeaponTreeOptions.Clear();

        var type = _weaponTypeSel?.TypeCn;
        if (_weaponTrees != null && !string.IsNullOrEmpty(type))
        {
            foreach (var t in _weaponTrees.OfType(type))
                WeaponTreeOptions.Add(new WeaponTreeOption { Text = t.Display, Tree = t });
        }

        _weaponTreeSel = null;
        OnPropertyChanged(nameof(WeaponTreeSelected));
        OnPropertyChanged(nameof(IsWeaponTreeEnabled));
        OnPropertyChanged(nameof(WeaponTreeEmpty));
        RebuildWeaponItems();
    }

    private void RebuildWeaponItems()
    {
        WeaponItemOptions.Clear();
        if (_weaponTreeSel?.Tree != null)
        {
            // 「按存档解锁」时，加工屋还没出现的武器给个标记（仍可选，只是提醒）
            IReadOnlySet<string>? unlocked = UseUnlockedOnly ? UnlockedOf(CurrentSlot())?.WeaponNames : null;

            // 三级：树上的每一把，按「层数缩进 + 支线标记」排，像游戏里的武器树那样
            // 从主干一路往深，分叉出来的支线另起一行带「└」。
            foreach (var st in _weaponTreeSel.Tree.Stages)
            {
                var w = st.Weapon;
                bool locked = unlocked != null && !unlocked.Contains(w.Name);
                // 缩进只能靠「文字里的可见字符」：空白字符在选中框里会被吃掉，
                // 靠 Margin 绑定也不稳（下拉选中框用的模板不跟 ItemTemplate 走）。
                // 所以用细虚线「┄」当树干引导，层数一目了然。
                string pad = st.Indent > 0 ? new string('┄', st.Indent) + " " : "";
                WeaponItemOptions.Add(new WeaponItemOption
                {
                    Text = pad + (st.IsBranchStart ? "└ " : "") + st.Name + " · " + st.Info +
                           (locked ? " · 未解锁" : ""),
                    Weapon = w,
                });
            }
        }

        _weaponItemSel = null;
        OnPropertyChanged(nameof(WeaponItemSelected));
        OnPropertyChanged(nameof(IsWeaponItemEnabled));
        OnPropertyChanged(nameof(WeaponItemEmpty));
    }

    /// <summary>按名字选武器：预设载入、启动参数都走这里，顺带把三级下拉摆到对应位置。</summary>
    public void SelectWeapon(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            ClearWeapon();
            return;
        }

        var w = MhwDatabase.Current.Weapons.FirstOrDefault(x => x.Name == name);
        if (w == null)
        {
            ClearWeapon();
            return;
        }

        var tree = _weaponTrees?.TreeOf(w.Name);
        if (tree != null)
        {
            // 一级：切到该武器所属的类型（会重建二级）
            if (_weaponTypeSel?.TypeCn != tree.TypeCn)
            {
                _weaponTypeSel = WeaponTypeOptions.FirstOrDefault(o => o.TypeCn == tree.TypeCn);
                OnPropertyChanged(nameof(WeaponTypeSelected));
                OnPropertyChanged(nameof(WeaponTypeEmpty));
                RebuildWeaponTrees();
            }

            _weaponTreeSel = WeaponTreeOptions.FirstOrDefault(o => ReferenceEquals(o.Tree, tree));
            OnPropertyChanged(nameof(WeaponTreeSelected));
            RebuildWeaponItems();

            _weaponItemSel = WeaponItemOptions.FirstOrDefault(o => o.Weapon?.Name == w.Name);
            OnPropertyChanged(nameof(WeaponItemSelected));
        }

        ApplyWeapon(w);
    }

    private void ApplyWeapon(WeaponDto w)
    {
        WeaponName = w.Name;
        _weaponSlotText = w.Slots.Count == 0 ? "" : string.Join("-", w.Slots);
        OnPropertyChanged(nameof(WeaponText));
    }

    public void ClearWeapon()
    {
        WeaponName = "";
        _weaponSlotText = "";

        // 三个下拉一起回到初始：没有类型 → 衍生、武器自然空着
        _weaponTypeSel = null;
        OnPropertyChanged(nameof(WeaponTypeSelected));
        OnPropertyChanged(nameof(WeaponTypeEmpty));
        RebuildWeaponTrees();
        OnPropertyChanged(nameof(WeaponText));
    }

    // ═════════ 护石 ═════════

    private void RefreshCharmPicks()
    {
        var db = MhwDatabase.Current;
        string q = _charmQuery.Trim();

        CharmPicks.Clear();
        if (q.Length == 0)
        {
            CharmPickOpen = false;
            // 不输入就什么都不列：默认态不该摆一个「自动」条目像已经选中了它
            return;
        }

        // 搜索时可一键改回自动（放在候选最后，避免和真实护石混在开头）
        var src = db.Charms.AsEnumerable();
        if (CurrentSlot() != null && CharmRarityCap < 12)
            src = src.Where(c => c.Rarity <= CharmRarityCap);
        if (q.Length > 0)
            src = src.Where(c => c.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                              || c.SkillText.Contains(q, StringComparison.OrdinalIgnoreCase));

        foreach (var c in src.OrderByDescending(c => c.Rarity).Take(30))
            CharmPicks.Add(new CharmPick { Name = c.Name, SubText = c.SkillText });

        // 候补最后给一条「不要指定了」，用来从某个护石改回自动
        CharmPicks.Add(new CharmPick { IsAuto = true });
        CharmPickOpen = CharmPicks.Count > 0;
    }

    public void PickCharm(CharmPick? pick)
    {
        if (pick == null) return;
        CharmName = pick.IsAuto ? "" : pick.Name;
        CharmQuery = "";
        CharmPicks.Clear();
        CharmPickOpen = false;
    }

    /// <summary>护石改回「自动（按目标择优）」。</summary>
    public void ClearCharm()
    {
        CharmName = "";
        CharmQuery = "";
        CharmPicks.Clear();
    }

    // ═════════ 求解 ═════════

    public async void Solve()
    {
        if (IsBusy) return;

        if (Goals.Count == 0)
        {
            SummaryText = "先加至少一个目标技能";
            return;
        }

        var slot = CurrentSlot();
        if (UseOwnedDecos && slot == null)
        {
            SummaryText = "当前没有可用角色：先用右上角「打开存档」读一次";
            return;
        }

        // 列表顺序就是优先级，档位决定达不成时是「否决 / 扣分 / 无所谓」
        var goals = Goals.Select((g, i) => new SkillGoal(g.Name, g.Level, i, g.Tier)).ToList();
        var stock = new Dictionary<int, int>();
        if (slot != null)
            foreach (var d in slot.Box.Decorations)
            {
                int id = (int)d.ItemId;
                stock[id] = stock.TryGetValue(id, out int v) ? v + (int)d.Quantity : (int)d.Quantity;
            }

        // 按存档解锁：候选由加工屋位图白名单接管（护石没有位图，仍按 MR 估上限）
        if (UseUnlockedOnly && slot == null)
        {
            SummaryText = "「按存档解锁」要读存档：先选一个角色";
            return;
        }

        var opt = new LoadoutOptions
        {
            WeaponName = string.IsNullOrEmpty(_weaponName) ? null : _weaponName,
            CharmName = string.IsNullOrEmpty(_charmName) ? null : _charmName,
            UseOnlyOwnedDecorations = UseOwnedDecos,
            DecorationStock = stock,
            MaxResults = 12,
            // 0 = 不限时间：一路跑到穷举完或收敛，拿的是这套候选池里最好的那些。
            // 等得久由界面的加载动画 + 「停止计算」兜着，不再靠砍时间给次优解。
            TimeBudgetMs = 0,
            MaxArmorRarity = SelectedRarityValue,
            // 防具稀有度阶段下限：显式选「最高 R{n}」时求解器自动取 n-1；
            // 「按存档解锁」没有直接数字，用角色进度估出来的阶段（与护石上限同一口径）
            MinArmorRarity = UseUnlockedOnly ? Math.Max(1, EstimateRarityCap() - 1) : 0,
            MaxCharmRarity = CharmRarityCap,
            CraftableArmor = UseUnlockedOnly ? UnlockedOf(slot)?.ArmorNames : null,
            Mode = ModeValue,
            ExcludedSkills = Excludes.Select(e => e.Name).ToHashSet(StringComparer.Ordinal),
            ExcludedPieces = EquipExcludes.Count == 0
                ? null
                : EquipExcludes.Select(e => e.Name).ToHashSet(StringComparer.Ordinal),
            DetailedLogDirectory = DetailedLogEnabled ? AppSettingsStore.LogDirectory : null,
            DetailedLogContext = new Dictionary<string, string>
            {
                ["触发方式"] = "界面点击「开始计算」",
                ["存档文件"] = _save?.FilePath ?? "（未读取存档）",
                ["角色"] = slot != null
                    ? $"{slot.DisplayName}（槽位 {slot.SlotNumber}，HR {slot.HunterRank} / MR {slot.MasterRank}）"
                    : "（未选择角色）",
                ["库存口径"] = UseOwnedDecos
                    ? (slot != null
                        ? $"只用库存珠子（道具箱 + 装备镶嵌合并：{slot.Box.Decorations.Count} 种 / {slot.Box.TotalDecorationCount} 颗）"
                        : "只用库存珠子")
                    : "珠子不限（视为每种 99 颗）",
                ["可用装备口径"] = UseUnlockedOnly
                    ? (slot != null && UnlockedOf(slot) is { } ug
                        ? $"按存档解锁（加工屋白名单：防具 {ug.ArmorNames.Count} 件 / 武器 {ug.WeaponNames.Count} 把）"
                        : "按存档解锁（加工屋白名单）")
                    : $"稀有度上限 R{SelectedRarityValue}",
                ["详细日志"] = DetailedLogEnabled ? $"开启 → {AppSettingsStore.LogDirectory}" : "关闭",
            },
        };
        IsBusy = true;
        HasResults = false;
        Results.Clear();
        _cancelSolve = false;
        _progressNodes = 0;
        _progressFound = 0;
        _solveStartedAt = Environment.TickCount64;
        LoadingText = "正在搜索配装…";
        SummaryText = "计算中…（不限时，找最优解；随时可以停止）";
        OnPropertyChanged(nameof(ShowEmptyState));

        // 进度只从后台线程写两个整数（volatile），界面靠下面的计时器刷新 ——
        // 这样即使某次回调被丢掉（长时间搜索里很常见），"已用几秒"也在一直走，不会看着像卡死。
        void OnProgress(LoadoutProgress p)
        {
            _progressNodes = (int)Math.Min(int.MaxValue, p.Nodes);
            _progressFound = p.Found;
        }

        StartLoadingTicker();

        LoadoutReport report;
        try
        {
            report = await Task.Run(() => LoadoutSolver.Solve(goals, opt,
                                                             () => _cancelSolve, OnProgress));
        }
        catch (Exception ex)
        {
            StopLoadingTicker();
            IsBusy = false;
            SummaryText = "计算失败：" + ex.Message;
            OnPropertyChanged(nameof(ShowEmptyState));
            return;
        }

        StopLoadingTicker();
        IsBusy = false;
        Results.Clear();
        int rank = 1;
        foreach (var r in report.Results)
            Results.Add(ToCard(r, rank++));

        HasResults = Results.Count > 0;

        // 结果提示只说关键数字：这套结果是穷举完的（最优）、收敛的，还是被用户停下的
        string how = report.Cancelled ? "（已停止，下面是停止前找到的）"
                  : report.Exhausted ? "（已穷举完，候选池内最优）"
                  : report.Converged ? "（已收敛，再搜也不会更好）"
                  : report.TimedOut ? "（超时截断）" : "";
        SummaryText = report.HasResults
            ? $"找到 {report.Results.Count} 套 · 搜索 {report.ExploredNodes / 10000} 万组合 · " +
              $"{report.ElapsedMs / 1000.0:0.0} 秒{how} · {report.Note}"
            : report.Note;
        OnPropertyChanged(nameof(ShowEmptyState));
        SetContext(_save, _slotNumber);
    }

    /// <summary>「停止计算」：搜索每 16k 个节点问一次，返回 true 就收工交已找到的方案。</summary>
    public void CancelSolve()
    {
        if (IsBusy) _cancelSolve = true;
    }


    // ── 加载动画的计时器 ──
    // 搜索在后台线程跑，进度数字由 Core 回调写进来（只写两个 int）；
    // 真正刷新界面的是这个 200ms 的计时器，所以「已用 x 秒」一定会动。
    private EventHandler? _loadingFrameHandler;
    private long _solveStartedAt;
    private volatile int _progressNodes;
    private volatile int _progressFound;

    private void StartLoadingTicker()
    {
        StopLoadingTicker();
        long lastPaint = 0;
        void OnFrame(object? s, EventArgs e)
        {
            if (!IsBusy) { StopLoadingTicker(); return; }
            long now = Environment.TickCount64;
            if (now - lastPaint < 120) return;   // 每帧都改文字没必要，120ms 一次够看
            lastPaint = now;
            long ms = now - _solveStartedAt;
            string elapsed = ms >= 1000 ? $"{ms / 1000.0:0.0} 秒" : $"{ms} 毫秒";
            int nodes = _progressNodes;
            int found = _progressFound;
            LoadingText = nodes > 0
                ? $"已用 {elapsed} · 已搜索 {nodes / 10000} 万种组合 · 已找到 {found} 套方案"
                : $"已用 {elapsed} · 正在展开候选组合…";
        }
        // 用渲染帧回调而不是 DispatcherTimer：搜索占满 CPU 时计时器容易被饿死，
        // 帧回调跟着画面刷新走，只要窗口还在重绘就一定在动。
        System.Windows.Media.CompositionTarget.Rendering += OnFrame;
        _loadingFrameHandler = OnFrame;
    }

    private void StopLoadingTicker()
    {
        if (_loadingFrameHandler != null)
        {
            System.Windows.Media.CompositionTarget.Rendering -= _loadingFrameHandler;
            _loadingFrameHandler = null;
        }
    }

    // ───────── 方案卡：游戏装备栏式装备行 + 状态页式技能行 ─────────

    /// <summary>
    /// 构造装备行时使用的珠子数据（来自求解结果或已存方案）。
    /// HostSlotLevel = 实际落入的孔位等级（旧存档未知为 0）；
    /// RequiredLevel = 珠子本身需要的孔位等级（1 级珠可以插进 2/3/4 级孔）。
    /// </summary>
    private sealed record EquipDecoData(int HostSlotLevel, int RequiredLevel, string DecoName, string GainText,
                                        string IconName, DecorationCatalog.DecoInfo? Info);

    private static readonly Color[] SkillColors =
    {
        Color.FromRgb(0x8B, 0x6B, 0x4F), Color.FromRgb(0x7B, 0x4A, 0x5A), Color.FromRgb(0x3F, 0x7A, 0x74),
        Color.FromRgb(0x5B, 0x4B, 0x8A), Color.FromRgb(0x4A, 0x6E, 0x9E), Color.FromRgb(0x4F, 0x7B, 0x5A),
        Color.FromRgb(0x8A, 0x4A, 0x55), Color.FromRgb(0x8A, 0x70, 0x40), Color.FromRgb(0x3E, 0x7F, 0x8F),
        Color.FromRgb(0x45, 0x6A, 0x9E), Color.FromRgb(0x6B, 0x5A, 0x8A), Color.FromRgb(0x66, 0x6A, 0x4A),
    };

    private static readonly Dictionary<string, Brush> SkillBrushCache = new(StringComparer.Ordinal);

    private static Brush SkillBrush(string name)
    {
        if (SkillBrushCache.TryGetValue(name, out var hit)) return hit;
        unchecked
        {
            uint h = 17;
            foreach (char c in name) h = h * 31 + c;
            var b = new SolidColorBrush(SkillColors[h % (uint)SkillColors.Length]);
            b.Freeze();
            SkillBrushCache[name] = b;
            return b;
        }
    }

    private static Dictionary<string, int>? _skillMaxLevel;
    private static Dictionary<string, int> SkillMaxLevels()
    {
        if (_skillMaxLevel != null) return _skillMaxLevel;
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var s in MhwDatabase.Current.Skills)
            if (!string.IsNullOrEmpty(s.Name) && s.MaxLevel > 0) map[s.Name] = s.MaxLevel;
        return _skillMaxLevel = map;
    }

    private static int ParseSlotLevelFromText(string text)
    {
        int a = text.IndexOf('【');
        int b = text.IndexOf('】');
        if (a >= 0 && b > a && int.TryParse(text.AsSpan(a + 1, b - a - 1), out int v)) return v;
        return 0;
    }

    private static int[] ParseSlotLevels(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text == "—") return Array.Empty<int>();
        var list = new List<int>();
        foreach (string part in text.Split('-'))
            if (int.TryParse(part.Trim(), out int v) && v > 0) list.Add(v);
        return list.OrderByDescending(v => v).ToArray();
    }

    private static EquipRow MakeEquipRow(string partLabel, string name, string iconKind, string iconName,
        string slotText, IReadOnlyList<EquipDecoData> hostDecos,
        ArmorPieceDto? piece, WeaponDto? weapon, CharmDto? charm)
    {
        var slotLevels = ParseSlotLevels(slotText).ToList();
        // 旧已存方案没有记武器槽位时，用该武器上已记录的珠子反推槽位，至少能把已插的珠子展示出来
        if (slotLevels.Count == 0 && partLabel == "武器" && hostDecos.Count > 0)
            slotLevels = hostDecos.Select(d => d.HostSlotLevel > 0 ? d.HostSlotLevel : d.RequiredLevel)
                .Where(v => v > 0).OrderByDescending(v => v).ToList();

        var assigned = new int[slotLevels.Count];
        Array.Fill(assigned, -1);
        var used = new bool[hostDecos.Count];

        // ① 已知实际孔位等级时（新存方案 / 求解结果）先按真实孔位精确落位
        for (int s = 0; s < slotLevels.Count; s++)
        {
            int lv = slotLevels[s];
            for (int i = 0; i < hostDecos.Count; i++)
            {
                if (used[i] || hostDecos[i].HostSlotLevel != lv) continue;
                used[i] = true;
                assigned[s] = i;
                break;
            }
        }

        // ② 旧方案只记了珠子需求等级：1 级珠可以插进 2/3/4 级孔，
        //    按需求从高到低放进能容纳它的最小空孔，避免高需求珠子被低需求珠子挤掉。
        var leftovers = Enumerable.Range(0, hostDecos.Count)
            .Where(i => !used[i])
            .OrderByDescending(i => hostDecos[i].RequiredLevel)
            .ThenBy(i => i)
            .ToList();
        foreach (int di in leftovers)
        {
            int need = hostDecos[di].RequiredLevel;
            int best = -1;
            for (int s = 0; s < slotLevels.Count; s++)
            {
                if (assigned[s] >= 0 || slotLevels[s] < need) continue;
                if (best < 0 || slotLevels[s] < slotLevels[best]) best = s;
            }
            if (best >= 0) assigned[best] = di;
        }

        var bars = new List<EquipSlotBar>(slotLevels.Count);
        for (int s = 0; s < slotLevels.Count; s++)
        {
            int lv = slotLevels[s];
            int hit = assigned[s];
            if (hit >= 0)
            {
                var d = hostDecos[hit];
                int req = d.RequiredLevel > 0 ? d.RequiredLevel : lv;
                string reqText = req == lv ? $"{lv} 级槽" : $"{lv} 级槽（珠子需 {req} 级孔）";
                bars.Add(new EquipSlotBar
                {
                    SlotLevel = lv,
                    IsEmpty = false,
                    Label = string.IsNullOrEmpty(d.DecoName) ? $"珠子【{lv}】" : d.DecoName,
                    GainText = d.GainText,
                    ToolTipText = $"点击查看珠子详情：{d.DecoName} · {reqText}" +
                                  (string.IsNullOrEmpty(d.GainText) ? "" : $"（{d.GainText}）"),
                    IconImage = IconProvider.Get("decos", d.IconName),
                    Info = d.Info,
                });
            }
            else
            {
                bars.Add(new EquipSlotBar
                {
                    SlotLevel = lv,
                    IsEmpty = true,
                    Label = $"空孔【{lv}】",
                    ToolTipText = $"{partLabel} · {name} 的 {lv} 级空孔",
                });
            }
        }

        string tip = $"{partLabel} · {name}";
        if (piece != null && !string.IsNullOrEmpty(piece.SkillText) && piece.SkillText != "—")
            tip += $"\n{piece.SkillText}";
        if (weapon != null) tip += $"\n{weapon.TypeCn} · {weapon.RarityText} · 槽位 {weapon.SlotText}";
        if (charm != null) tip += $"\n{charm.SkillText}";
        if (piece != null || weapon != null || charm != null) tip += "\n点击查看详情";

        return new EquipRow
        {
            PartLabel = partLabel,
            Name = name,
            IconKind = iconKind,
            IconName = iconName,
            IconImage = IconProvider.Get(iconKind, iconName),
            Slots = bars,
            ToolTipText = tip,
            Piece = piece,
            Weapon = weapon,
            Charm = charm,
        };
    }

    private static SkillRow MakeSkillRow(string name, int level, int maxLevel, int target,
        bool met, bool isGoal, bool isSetBonus, string tip)
    {
        int boxes = Math.Clamp(Math.Max(Math.Max(maxLevel, level), target), 1, 10);
        var pips = new List<PipDot>(boxes);
        for (int i = 1; i <= boxes; i++) pips.Add(new PipDot { Filled = i <= level });
        string levelText = isGoal && target > 0 && !met
            ? $"等级 {level}/{target}"
            : $"等级 {level}";
        return new SkillRow
        {
            Name = name,
            Initial = name.Length > 0 ? name.Substring(0, 1) : "?",
            IconBrush = SkillBrush(name),
            Level = level,
            MaxLevel = boxes,
            Target = target,
            Met = met,
            IsGoal = isGoal,
            IsSetBonus = isSetBonus,
            LevelText = levelText,
            TipText = tip,
            Pips = pips,
        };
    }

    private static IReadOnlyList<SkillRow> BuildSkillRows(LoadoutResult r, CharmDto? charm)
    {
        var levels = new Dictionary<string, int>(StringComparer.Ordinal);
        void Add(string name, int lv)
        {
            if (string.IsNullOrWhiteSpace(name) || lv <= 0) return;
            levels[name] = levels.TryGetValue(name, out int old) ? old + lv : lv;
        }

        foreach (var p in r.Pieces)
            if (FindPiece(p.Name) is { } piece)
                foreach (var s in piece.Skills) Add(s.Name, s.Level);
        if (charm != null)
            foreach (var s in charm.Skills) Add(s.Name, s.Level);
        foreach (var d in r.Decorations)
            if (DecorationCatalog.LookupName(d.DecoName) is { } info)
                foreach (var s in info.Skills) Add(s.Name, s.Level);

        var bonusHits = new Dictionary<string, SetBonusHit>(StringComparer.Ordinal);
        foreach (var b in r.SetBonusHits)
        {
            bonusHits[b.Name] = b;
            levels[b.Name] = Math.Max(levels.TryGetValue(b.Name, out int old) ? old : 0, b.Level);
        }

        var rows = new List<SkillRow>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var g in r.Skills)
        {
            seen.Add(g.Name);
            bonusHits.TryGetValue(g.Name, out var hit);
            int max = SkillMaxLevelOf(g.Name, g.Target, g.Level, g.IsSetBonus, hit);
            string tip = g.IsSetBonus
                ? $"目标 Lv{g.Target} · 套装技能 Lv{g.Level}" + (hit != null ? $"（{hit.Pieces} 件）" : "")
                : $"目标 Lv{g.Target} · 装备 +{g.GearLevel} · 珠子 +{g.DecoLevel}";
            rows.Add(MakeSkillRow(g.Name, g.Level, max, g.Target, g.Met, true, g.IsSetBonus, tip));
        }

        foreach (var kv in levels.Where(x => !seen.Contains(x.Key))
                                 .OrderByDescending(x => x.Value)
                                 .ThenBy(x => x.Key, StringComparer.Ordinal))
        {
            bonusHits.TryGetValue(kv.Key, out var hit);
            bool isSet = hit != null;
            int max = SkillMaxLevelOf(kv.Key, 0, kv.Value, isSet, hit);
            int lv = Math.Min(kv.Value, max);
            string tip = isSet ? $"套装技能 Lv{lv}（{hit!.Pieces} 件）" : "装备/护石/珠子提供，不在目标内";
            rows.Add(MakeSkillRow(kv.Key, lv, max, 0, true, false, isSet, tip));
        }

        return rows;
    }

    private static int SkillMaxLevelOf(string name, int target, int level, bool isSetBonus, SetBonusHit? hit)
    {
        int max = 1;
        if (hit != null && hit.MaxLevel > 0) max = hit.MaxLevel;
        else if (isSetBonus &&
                 MhwDatabase.Current.SetBonusByName.TryGetValue(name, out var bto) &&
                 bto.Ranks.Count > 0)
            max = bto.Ranks.Max(x => x.Level);
        else if (SkillMaxLevels().TryGetValue(name, out int dbMax) && dbMax > 0)
            max = dbMax;
        return Math.Max(max, Math.Max(level, target));
    }

    private static LoadoutCard ToCard(LoadoutResult r, int rank)
    {
        var db = MhwDatabase.Current;
        string charmName = string.IsNullOrWhiteSpace(r.CharmName) ? "—" : r.CharmName;
        CharmDto? charmDto = charmName == "—" ? null : db.Charms.FirstOrDefault(c => c.Name == charmName);
        WeaponDto? weaponDto = !string.IsNullOrEmpty(r.WeaponName) && r.WeaponName != "（未指定武器）"
            ? db.Weapons.FirstOrDefault(w => w.Name == r.WeaponName)
            : null;

        var decosByHost = r.Decorations
            .GroupBy(d => d.HostName, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(d =>
            {
                var info = DecorationCatalog.LookupName(d.DecoName);
                return new EquipDecoData(
                    d.SlotLevel, info?.Slot ?? d.SlotLevel,
                    d.DecoName, d.GainText, d.DecoName, info);
            }).ToList(),
                StringComparer.Ordinal);

        var equipRows = new List<EquipRow>();

        // 武器行（没选武器就不占一行）
        if (weaponDto != null)
        {
            decosByHost.TryGetValue(r.WeaponName, out var wDecos);
            equipRows.Add(MakeEquipRow("武器", r.WeaponName, "weapons", r.WeaponName,
                weaponDto.SlotText, wDecos ?? new List<EquipDecoData>(), null, weaponDto, null));
        }

        // 五件防具
        foreach (var p in r.Pieces)
        {
            decosByHost.TryGetValue(p.Name, out var pDecos);
            equipRows.Add(MakeEquipRow(p.PartCn, p.Name, "armors", p.Name,
                p.SlotText, pDecos ?? new List<EquipDecoData>(), FindPiece(p.Name), null, null));
        }

        // 护石行
        if (charmDto != null)
        {
            equipRows.Add(MakeEquipRow("护石", charmName, "charms", charmName,
                "—", Array.Empty<EquipDecoData>(), null, null, charmDto));
        }

        return new LoadoutCard
        {
            RankText = $"#{rank}",
            BadgeText = r.BadgeText,
            AltTag = r.AltTag,
            FullyMet = r.FullyMet,
            TopMet = r.MustOk,
            MetaText = $"防御 {r.Defense}",
            CharmText = r.CharmName == "—"
                ? "护石 无（装备与珠子已够）"
                : r.CharmGain > 0
                    ? $"护石 {r.CharmName}（+{r.CharmGain} 级）"
                    : $"护石 {r.CharmName}（未用到）",
            WeaponName = weaponDto != null ? r.WeaponName : "",
            CharmName = charmDto != null ? charmName : "—",
            Pieces = r.Pieces.Select(p => new PieceRow
            {
                PartCn = p.PartCn,
                Name = p.Name,
                SlotText = p.SlotText,
                SkillText = p.SkillText,
                SetTag = p.BonusName,
                Piece = FindPiece(p.Name),
            }).ToList(),
            Decos = r.Decorations.Select(d => new DecoLine
            {
                HostName = PartLabelOf(d.HostName),
                Text = string.IsNullOrEmpty(d.GainText) ? d.DecoName : $"{d.DecoName} · {d.GainText}",
                IconName = d.DecoName,
                SlotLevel = d.SlotLevel,
                Info = DecorationCatalog.LookupName(d.DecoName),
            }).ToList(),
            EquipRows = equipRows,
            SkillRows = BuildSkillRows(r, charmDto),
            GearPills = r.Skills.Where(s => s.Tier != GoalTier.Bonus && s.GearLevel > 0).Select(s => new SkillPill
            {
                Text = s.IsSetBonus ? s.Text : s.GearText,
                Met = s.Met,
                IsSetBonus = s.IsSetBonus,
            }).ToList(),
            DecoPills = r.Skills.Where(s => s.Tier != GoalTier.Bonus && s.DecoLevel > 0).Select(s => new SkillPill
            {
                Text = s.DecoText,
                Met = s.Met,
            }).ToList(),
            MissPills = r.Skills.Where(s => !s.Met && s.Tier != GoalTier.Bonus).Select(s => new SkillPill
            {
                Text = s.Text,
                Miss = true,
                IsSetBonus = s.IsSetBonus,
            }).ToList(),
            ExtraPills = r.Skills.Where(s => s.Tier == GoalTier.Bonus).Select(s => new SkillPill
            {
                Text = s.Level > 0 ? $"{s.Name} +{s.Level}" : s.Name,
                Met = s.Level > 0,
            }).ToList(),
            BonusText = r.BonusLine == "无套装技能" ? "" : r.BonusLine,
            SlotText = r.SlotText,
            EmptySlotText = r.EmptySlotText,
            HasEmptySlot = r.EmptySlots.Count > 0,
            SourceText = r.SourceLine,
            CapText = r.CapNoteText,
        };
    }

    // ───────── 预设（配装要求）与已存方案（装备快照） ─────────
    private readonly LoadoutStoreData _store = LoadoutStore.Load();
    private bool _suppressPresetApply;
    private bool _suppressBuildOpen;

    /// <summary>保存下来的配装要求，可在下拉里一键调出来。</summary>
    public ObservableCollection<LoadoutPreset> Presets { get; } = new();

    /// <summary>保存下来的装备方案，可存多套。</summary>
    public ObservableCollection<SavedBuild> Builds { get; } = new();

    /// <summary>已存方案库弹窗里直接展示的完整方案卡（每条快照转成与结果区相同的卡片模型）。</summary>
    public ObservableCollection<SavedBuildPreview> BuildPreviews { get; } = new();

    private LoadoutPreset? _selectedPreset;
    /// <summary>选中即应用（现代配置下拉的做法：换一个就直接生效，不用再点「载入」）。</summary>
    public LoadoutPreset? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (ReferenceEquals(_selectedPreset, value)) return;
            _selectedPreset = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedPreset));
            OnPropertyChanged(nameof(SavePresetLabel));
            OnPropertyChanged(nameof(CurrentPresetName));
            OnPropertyChanged(nameof(CurrentPresetSummary));
            if (!_suppressPresetApply) LoadPreset();
            if (IsConfigDialogOpen) RebuildConfigSlots();
        }
    }
    public bool HasSelectedPreset => _selectedPreset != null;
    public bool HasPresets => Presets.Count > 0;
    public bool HasBuilds => Builds.Count > 0;

    /// <summary>卡片里显示的「当前配置」名字。</summary>
    public string CurrentPresetName => _selectedPreset?.Name ?? "临时条件（还没存成配置）";
    public string CurrentPresetSummary => _selectedPreset?.SummaryText
        ?? "改好目标后点「保存当前配置」，就有一条能调回来";

    /// <summary>主按钮文案：有当前配置就是「覆盖保存」，否则是「保存为配置」。</summary>
    public string SavePresetLabel => _selectedPreset == null ? "保存为配置" : "保存改动";

    // ───────── 配置库（点按钮弹出来的条目列表） ─────────
    private bool _isConfigDialogOpen;
    public bool IsConfigDialogOpen { get => _isConfigDialogOpen; private set => Set(ref _isConfigDialogOpen, value); }

    /// <summary>配置库里的条目（每次打开/改动后重建，带上「是不是当前这套」）。</summary>
    public ObservableCollection<ConfigSlotRow> ConfigSlots { get; } = new();
    public string ConfigSlotCountText => Presets.Count == 0 ? "还没有配置" : $"{Presets.Count} 条配置";
    public bool HasConfigSlots => Presets.Count > 0;

    // ───── 弹窗两种模式：配装配置库（载入/改名/删除） / 保存配置（覆盖某条 或 另存为新配置） ─────
    private bool _isSaveMode;
    public bool IsSaveMode
    {
        get => _isSaveMode;
        private set
        {
            if (_isSaveMode == value) return;
            _isSaveMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ConfigDialogTitle));
            OnPropertyChanged(nameof(ConfigDialogSubtitle));
            OnPropertyChanged(nameof(SaveAsNewLabel));
        }
    }
    public string ConfigDialogTitle => IsSaveMode ? "保存配置" : "配装配置库";
    public string ConfigDialogSubtitle => IsSaveMode ? "覆盖已有配置（只换内容，名字不变），或者另存为新配置" : "";

    /// <summary>下一个默认配置名：配置1、配置2……取第一个没被占用的。</summary>
    public string NextNewConfigName
    {
        get
        {
            for (int n = 1; ; n++)
            {
                string name = $"配置{n}";
                if (Presets.All(p => p.Name != name)) return name;
            }
        }
    }
    public string SaveAsNewLabel => $"另存为新配置（{NextNewConfigName}）";

    public void OpenConfigLibrary()
    {
        IsSaveMode = false;
        IsNamingPreset = false;
        RebuildConfigSlots();
        IsConfigDialogOpen = true;
    }

    public void CloseConfigLibrary()
    {
        IsConfigDialogOpen = false;
        IsNamingPreset = false;
        IsSaveMode = false;
    }

    private void RebuildConfigSlots()
    {
        ConfigSlots.Clear();
        for (int i = 0; i < Presets.Count; i++)
        {
            var p = Presets[i];
            ConfigSlots.Add(new ConfigSlotRow
            {
                SlotNo = (i + 1).ToString("00"),
                Preset = p,
                Name = p.Name,
                Summary = p.SummaryText,
                UpdatedText = p.UpdatedText,
                IsCurrent = ReferenceEquals(p, _selectedPreset),
                SaveMode = IsSaveMode,
            });
        }
        OnPropertyChanged(nameof(ConfigSlotCountText));
        OnPropertyChanged(nameof(HasConfigSlots));
        OnPropertyChanged(nameof(NextNewConfigName));
        OnPropertyChanged(nameof(SaveAsNewLabel));
    }

    /// <summary>条目上点「载入」：换条件并关掉配置库。</summary>
    public void LoadConfigSlot(ConfigSlotRow? row)
    {
        if (row == null) return;
        SelectedPreset = row.Preset;
        CloseConfigLibrary();
    }

    /// <summary>条目上点「改名」：弹命名条，改的是这一行，不一定是当前配置。</summary>
    public void BeginRenameSlot(ConfigSlotRow? row)
    {
        if (row == null) return;
        _renameTarget = row.Preset;
        _namingIsRename = true;
        PresetNameInput = row.Preset.Name;
        IsNamingPreset = true;
        OnPropertyChanged(nameof(PresetNamingTitle));
        OnPropertyChanged(nameof(PresetNamingHint));
    }

    /// <summary>配置库底部「把当前条件存成新配置」。</summary>
    public void BeginNewSlot()
    {
        if (Goals.Count == 0)
        {
            SummaryText = "先加几个目标技能，再保存配置";
            return;
        }
        _renameTarget = null;
        _namingIsRename = false;
        PresetNameInput = NextNewConfigName;
        IsNamingPreset = true;
        OnPropertyChanged(nameof(PresetNamingTitle));
        OnPropertyChanged(nameof(PresetNamingHint));
    }

    /// <summary>条目上点「删除」：删的不一定是当前配置，删当前时才清选中。</summary>
    public void DeleteConfigSlot(ConfigSlotRow? row)
    {
        if (row == null) return;
        bool wasCurrent = ReferenceEquals(row.Preset, _selectedPreset);
        Presets.Remove(row.Preset);

        if (wasCurrent)
        {
            _suppressPresetApply = true;
            SelectedPreset = Presets.FirstOrDefault();
            _suppressPresetApply = false;
            OnPropertyChanged(nameof(CurrentPresetName));
            OnPropertyChanged(nameof(CurrentPresetSummary));
        }

        Persist();
        RebuildConfigSlots();
        OnPropertyChanged(nameof(HasPresets));
        OnPropertyChanged(nameof(PresetsHint));
        SummaryText = $"已删除配置「{row.Name}」";
    }

    private LoadoutPreset? _renameTarget;

    private SavedBuild? _selectedBuild;
    /// <summary>选中即调出（下拉本身就是「打开这套方案」的动作）。</summary>
    public SavedBuild? SelectedBuild
    {
        get => _selectedBuild;
        set
        {
            if (ReferenceEquals(_selectedBuild, value)) return;
            _selectedBuild = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedBuild));
            OnPropertyChanged(nameof(SelectedBuildSubText));
            if (!_suppressBuildOpen && value != null) OpenBuild(value);
        }
    }
    public bool HasSelectedBuild => _selectedBuild != null;
    public string SelectedBuildSubText => _selectedBuild?.SubText ?? "";
    public string BuildsPlaceholder => Builds.Count == 0 ? "还没有存过方案" : "选一套方案调出";

    public string PresetsHint => Presets.Count == 0
        ? "把常用的一套要求存下来，下次一键调出"
        : "点「载入配置」挑一条载入，也能在那里改名、删除";
    public string BuildsHint => Builds.Count == 0
        ? "算出方案后，点结果卡右上角「保存这套」，这里就会出现"
        : "选中就摆回右边；不想要了在「⋯」里删";

    // ───────── 已存方案库（弹窗回看保存下来的装备方案快照） ─────────
    private bool _isBuildsDialogOpen;
    public bool IsBuildsDialogOpen { get => _isBuildsDialogOpen; private set => Set(ref _isBuildsDialogOpen, value); }
    public string SavedBuildsLabel => Builds.Count == 0 ? "查看已存方案" : $"查看已存方案（{Builds.Count}）";

    public void OpenBuildsLibrary()
    {
        RebuildBuildPreviews();
        OnPropertyChanged(nameof(SavedBuildsLabel));
        IsBuildsDialogOpen = true;
    }

    public void CloseBuildsLibrary() => IsBuildsDialogOpen = false;

    private void RebuildBuildPreviews()
    {
        BuildPreviews.Clear();
        for (int i = 0; i < Builds.Count; i++)
        {
            BuildPreviews.Add(new SavedBuildPreview
            {
                Build = Builds[i],
                Card = ToCard(Builds[i], i + 1, forLibrary: true),
            });
        }
    }

    /// <summary>在已存方案库里点「查看」：摆回右边结果区并收起弹窗。</summary>
    public void ViewSavedBuild(SavedBuild? b)
    {
        if (b == null) return;
        OpenBuild(b);
        IsBuildsDialogOpen = false;
    }

    private bool _isNamingPreset;
    private bool _namingIsRename;
    public bool IsNamingPreset { get => _isNamingPreset; private set => Set(ref _isNamingPreset, value); }

    public string PresetNamingTitle => _namingIsRename ? "改个名字" : "给这套配置起个名字";
    public string PresetNamingHint => _namingIsRename ? "只改名字，目标技能不动" : "同名配置会被覆盖";

    private string _presetNameInput = "";
    public string PresetNameInput { get => _presetNameInput; set => Set(ref _presetNameInput, value); }

    /// <summary>
    /// 「保存当前配置」：还没存过任何配置 → 直接存成「配置N」，不弹窗；
    /// 已经存过 → 弹保存配置窗，可以选一条覆盖（只换内容不换名字），或者另存为新配置。
    /// </summary>
    public void SavePresetNow()
    {
        if (Goals.Count == 0)
        {
            SummaryText = "先加几个目标技能，再保存配置";
            return;
        }
        if (Presets.Count == 0)
        {
            SaveAsNewPreset();
            return;
        }
        OpenSaveDialog();
    }

    /// <summary>打开「保存配置」弹窗：列出已有配置，可覆盖某条（只换内容不换名字），或另存为新配置。</summary>
    public void OpenSaveDialog()
    {
        IsSaveMode = true;
        IsNamingPreset = false;
        RebuildConfigSlots();
        IsConfigDialogOpen = true;
    }

    /// <summary>保存配置窗里「另存为新配置（配置N）」：用默认名新建一条，不弹命名框。</summary>
    public void SaveAsNewPreset()
    {
        if (Goals.Count == 0)
        {
            SummaryText = "先加几个目标技能，再保存配置";
            return;
        }
        var preset = new LoadoutPreset { Name = NextNewConfigName };
        Presets.Add(preset);
        CommitPresetSave(preset, $"已保存配置「{preset.Name}」");
    }

    /// <summary>保存配置窗里某条记录上点「覆盖」：只换内容，名字不变。</summary>
    public void OverwriteConfigSlot(ConfigSlotRow? row)
    {
        if (row == null) return;
        if (Goals.Count == 0)
        {
            SummaryText = "先加几个目标技能，再保存配置";
            return;
        }
        CommitPresetSave(row.Preset, $"已覆盖配置「{row.Preset.Name}」");
    }

    private void CommitPresetSave(LoadoutPreset preset, string doneText)
    {
        FillPreset(preset);

        _suppressPresetApply = true;   // 刚存的这套就是当前条件，别反过来再应用一次
        SelectedPreset = preset;
        _suppressPresetApply = false;

        Persist();
        IsNamingPreset = false;
        IsConfigDialogOpen = false;
        IsSaveMode = false;
        RebuildConfigSlots();
        OnPropertyChanged(nameof(SelectedPreset));
        OnPropertyChanged(nameof(HasPresets));
        OnPropertyChanged(nameof(PresetsHint));
        OnPropertyChanged(nameof(CurrentPresetName));
        OnPropertyChanged(nameof(CurrentPresetSummary));
        OnPropertyChanged(nameof(SavePresetLabel));
        SummaryText = doneText;
    }

    /// <summary>「另存为…」：跟主保存按钮一致——没存过就直接存，存过就弹保存配置窗。</summary>
    public void BeginSavePreset() => SavePresetNow();

    /// <summary>「重命名」：改当前配置的名字（不动内容）。</summary>
    public void BeginRenamePreset()
    {
        if (_selectedPreset == null)
        {
            SummaryText = "先选一个配置再改名";
            return;
        }
        _renameTarget = _selectedPreset;
        _namingIsRename = true;
        PresetNameInput = _selectedPreset.Name;
        IsNamingPreset = true;
        OnPropertyChanged(nameof(PresetNamingTitle));
        OnPropertyChanged(nameof(PresetNamingHint));
    }

    public void CancelSavePreset() => IsNamingPreset = false;

    public void ConfirmSavePreset()
    {
        string name = (_presetNameInput ?? "").Trim();
        if (name.Length == 0)
        {
            SummaryText = "名字不能为空";
            return;
        }

        var renameTarget = _namingIsRename ? (_renameTarget ?? _selectedPreset) : null;
        if (renameTarget != null)
        {
            var clash = Presets.FirstOrDefault(p => p.Name == name && !ReferenceEquals(p, renameTarget));
            if (clash != null)
            {
                SummaryText = $"已经有一个叫「{name}」的配置了，换个名字";
                return;
            }
            renameTarget.Name = name;
            Persist();
            IsNamingPreset = false;
            RebuildConfigSlots();
            OnPropertyChanged(nameof(SelectedPreset));
            OnPropertyChanged(nameof(CurrentPresetName));
            SummaryText = $"已改名为「{name}」";
            return;
        }

        var preset = Presets.FirstOrDefault(p => p.Name == name);
        bool overwrite = preset != null;
        if (preset == null)
        {
            preset = new LoadoutPreset { Name = name };
            Presets.Add(preset);
        }

        FillPreset(preset);

        _suppressPresetApply = true;   // 刚存的这套就是当前条件，别反过来再应用一次
        SelectedPreset = preset;
        _suppressPresetApply = false;

        Persist();
        IsNamingPreset = false;
        RebuildConfigSlots();
        OnPropertyChanged(nameof(SelectedPreset));
        OnPropertyChanged(nameof(HasPresets));
        OnPropertyChanged(nameof(PresetsHint));
        SummaryText = (overwrite ? "已覆盖配置：" : "已保存配置：") + name;
    }

    private void FillPreset(LoadoutPreset preset)
    {
        preset.Goals = Goals.Select(g => new PresetGoal { Skill = g.Name, Level = g.Level, Tier = g.Tier }).ToList();
        preset.Weapon = _weaponName;
        preset.Charm = _charmName;
        preset.Excludes = Excludes.Select(e => e.Name).ToList();
        preset.ExcludedPieces = EquipExcludes.Select(e => e.Name).ToList();
        preset.Mode = (int)ModeValue;
        // -1 表示「仅已解锁」；其余存稀有度上限，兼容旧配置文件
        preset.MaxRarity = UseUnlockedOnly ? -1 : SelectedRarityValue;
        preset.UseOwned = UseOwnedDecos;
        preset.UpdatedText = DateTime.Now.ToString("MM-dd HH:mm");
    }

    private string AutoPresetName()
    {
        var head = Goals.Take(3).Select(g => g.Name + g.Level);
        string name = string.Join("+", head);
        if (Goals.Count > 3) name += "等";
        return name.Length == 0 ? "未命名配置" : name;
    }

    /// <summary>把选中的预设整套还原到左侧条件区（技能档位、武器、护石、排除、取向、稀有度）。</summary>
    public void LoadPreset()
    {
        var p = _selectedPreset;
        if (p == null)
        {
            SummaryText = "先在下拉里挑一个配置";
            return;
        }

        var db = MhwDatabase.Current;
        var bonusNames = db.SetBonusByName;
        Goals.Clear();
        int skipped = 0;
        foreach (var g in p.Goals)
        {
            var skill = db.Skills.FirstOrDefault(s => s.Name == g.Skill);
            if (skill == null) { skipped++; continue; }
            int max = Math.Max(1, skill.MaxLevel);
            bool isSet = bonusNames.TryGetValue(skill.Name, out var bto);
            if (isSet && bto!.Ranks.Count > 0) max = Math.Max(1, bto.Ranks.Max(r => r.Level));
            Goals.Add(new GoalRow
            {
                Name = skill.Name,
                MaxLevel = max,
                Level = Math.Clamp(g.Level, 1, max),
                Tier = g.Tier,
                IsSetBonus = isSet,
            });
            if (Goals.Count >= MaxGoals) break;
        }
        RegroupGoals();

        if (string.IsNullOrEmpty(p.Weapon)) ClearWeapon();
        else SelectWeapon(p.Weapon);

        CharmName = p.Charm ?? "";
        OnPropertyChanged(nameof(CharmText));
        OnPropertyChanged(nameof(HasCharm));
        SetExcludesFromText(string.Join("、", p.Excludes ?? new List<string>()));
        SetEquipExcludesFromText(string.Join("、", p.ExcludedPieces ?? new List<string>()));
        SelectedMode = ModePicks.FirstOrDefault(m => (int)m.Value == p.Mode) ?? ModePicks[0];
        // -1 = 仅已解锁；旧配置里一律是 12..5，落到对应稀有度那一项（跳过第 0 项「仅已解锁」）
        SelectedRarity = p.MaxRarity < 0
            ? RarityPicks[0]
            : RarityPicks.FirstOrDefault(r => !r.UnlockedOnly && r.Value == p.MaxRarity) ?? RarityPicks[1];
        UseOwnedDecos = p.UseOwned;

        SummaryText = $"已载入配置「{p.Name}」· {Goals.Count} 项目标" +
                      (skipped > 0 ? $"（{skipped} 项技能在当前数据库里找不到，已跳过）" : "");
    }

    public void DeletePreset()
    {
        if (_selectedPreset == null)
        {
            SummaryText = "先选一个配置再删";
            return;
        }
        string name = _selectedPreset.Name;
        Presets.Remove(_selectedPreset);

        // 删完顺手选中下一个，但不拿它覆盖当前正在调的条件
        _suppressPresetApply = true;
        SelectedPreset = Presets.FirstOrDefault();
        _suppressPresetApply = false;

        Persist();
        OnPropertyChanged(nameof(HasSelectedPreset));
        OnPropertyChanged(nameof(HasPresets));
        OnPropertyChanged(nameof(PresetsHint));
        SummaryText = $"已删除配置「{name}」";
    }

    /// <summary>把结果卡存成方案快照（自动命名：目标摘要 + 序号，不必打名字）。</summary>
    public void SaveBuild(LoadoutCard? card)
    {
        if (card == null) return;

        string goalPart = Goals.Count == 0 ? "配装" : AutoPresetName();
        string baseName = $"{goalPart} · {card.BadgeText}";
        string name = baseName;
        // 同一组结果可以存多套：重名时加序号，不覆盖之前存过的方案
        for (int n = 2; Builds.Any(b => b.Name == name); n++) name = $"{baseName}（{n}）";
        var build = new SavedBuild
        {
            Name = name,
            SavedText = DateTime.Now.ToString("MM-dd HH:mm"),
            Badge = card.BadgeText,
            AltTag = card.AltTag,
            FullyMet = card.FullyMet,
            Meta = card.MetaText,
            Charm = card.CharmText,
            Weapon = card.WeaponName,
            CharmName = card.CharmName,
            Pieces = card.Pieces.Select(p => new SavedPiece
            {
                Part = p.PartCn, Name = p.Name, Slot = p.SlotText, Skill = p.SkillText, SetTag = p.SetTag,
            }).ToList(),
            Decos = card.Decos.Select(d => new SavedDeco
            {
                Host = d.HostName, Text = d.Text, IconName = d.IconName, SlotLevel = d.SlotLevel,
            }).ToList(),
            SkillSnapshots = card.SkillRows.Select(s => new SavedSkill
            {
                Name = s.Name, Level = s.Level, MaxLevel = s.MaxLevel, Target = s.Target,
                IsGoal = s.IsGoal, Met = s.Met, IsSetBonus = s.IsSetBonus, Tip = s.TipText,
            }).ToList(),
            GearPills = card.GearPills.Select(ToSavedPill).ToList(),
            DecoPills = card.DecoPills.Select(ToSavedPill).ToList(),
            MissPills = card.MissPills.Select(ToSavedPill).ToList(),
            ExtraPills = card.ExtraPills.Select(ToSavedPill).ToList(),
            Bonus = card.BonusText,
            Slot = card.SlotText,
            EmptySlot = card.EmptySlotText,
            Source = card.SourceText,
            Cap = card.CapText,
        };

        Builds.Insert(0, build);

        Persist();

        // 存完让下拉停在这套上，但不触发「调出」——右边本来就是它
        _suppressBuildOpen = true;
        SelectedBuild = build;
        _suppressBuildOpen = false;

        OnPropertyChanged(nameof(HasBuilds));
        OnPropertyChanged(nameof(BuildsHint));
        OnPropertyChanged(nameof(BuildsPlaceholder));
        OnPropertyChanged(nameof(SavedBuildsLabel));
        SummaryText = $"已保存方案「{build.Name}」";
    }

    private static SavedPill ToSavedPill(SkillPill p) => new()
    {
        Text = p.Text, Met = p.Met, Miss = p.Miss, SetBonus = p.IsSetBonus,
    };

    /// <summary>把已存方案摆回右边结果区（替换当前结果，不重新求解）。</summary>
    public void OpenBuild(SavedBuild? b)
    {
        if (b == null) return;

        if (!ReferenceEquals(_selectedBuild, b))
        {
            _suppressBuildOpen = true;
            SelectedBuild = b;
            _suppressBuildOpen = false;
        }

        Results.Clear();
        Results.Add(ToCard(b));
        HasResults = true;
        OnPropertyChanged(nameof(ShowEmptyState));
        SummaryText = $"调出的方案「{b.Name}」· {b.SavedText} 保存";
    }

    public void DeleteBuild(SavedBuild? b)
    {
        if (b == null) return;
        bool wasShown = ReferenceEquals(b, _selectedBuild);
        Builds.Remove(b);
        Persist();

        if (wasShown)
        {
            _suppressBuildOpen = true;
            SelectedBuild = null;
            _suppressBuildOpen = false;
        }

        OnPropertyChanged(nameof(HasBuilds));
        OnPropertyChanged(nameof(BuildsHint));
        OnPropertyChanged(nameof(BuildsPlaceholder));
        OnPropertyChanged(nameof(SavedBuildsLabel));
        if (IsBuildsDialogOpen) RebuildBuildPreviews();
        SummaryText = $"已删除方案「{b.Name}」";
    }

    /// <summary>删掉下拉里当前这套。</summary>
    public void DeleteSelectedBuild() => DeleteBuild(_selectedBuild);

    private static string ParseSavedCharmName(SavedBuild b)
    {
        if (!string.IsNullOrWhiteSpace(b.CharmName)) return b.CharmName;
        string raw = (b.Charm ?? "").Trim();
        if (raw.Length == 0) return "—";
        if (raw.StartsWith("护石 ", StringComparison.Ordinal)) raw = raw.Substring(3).Trim();
        int cut = raw.IndexOf('（');
        if (cut > 0) raw = raw.Substring(0, cut).Trim();
        if (raw.Length == 0 || raw == "无" || raw == "—") return "—";
        return raw;
    }

    private static EquipDecoData SavedDecoData(SavedDeco d)
    {
        string icon = string.IsNullOrEmpty(d.IconName) ? d.Text.Split(" · ")[0].Trim() : d.IconName;
        var info = DecorationCatalog.LookupName(icon);
        int sep = d.Text.IndexOf(" · ", StringComparison.Ordinal);
        string label = sep >= 0 ? d.Text.Substring(0, sep).Trim() : d.Text.Trim();
        string gain = sep >= 0 ? d.Text.Substring(sep + 3).Trim() : "";
        int slot = d.SlotLevel > 0 ? d.SlotLevel : 0;
        int required = info?.Slot ?? ParseSlotLevelFromText(d.Text);
        return new EquipDecoData(slot, required, label, gain, icon, info);
    }

    private static IReadOnlyList<EquipRow> BuildSavedEquipRows(SavedBuild b)
    {
        var db = MhwDatabase.Current;
        var decosByHost = b.Decos
            .GroupBy(d => d.Host ?? "", StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(SavedDecoData).ToList(), StringComparer.Ordinal);

        var rows = new List<EquipRow>();

        string weaponName = b.Weapon ?? "";
        decosByHost.TryGetValue("武器", out var weaponDecos);
        weaponDecos ??= new List<EquipDecoData>();
        if (!string.IsNullOrWhiteSpace(weaponName))
        {
            var w = db.Weapons.FirstOrDefault(x => x.Name == weaponName);
            rows.Add(MakeEquipRow("武器", weaponName, "weapons", weaponName,
                w?.SlotText ?? "—", weaponDecos, null, w, null));
        }
        else if (weaponDecos.Count > 0)
        {
            rows.Add(MakeEquipRow("武器", "武器", "weapons", "", "—", weaponDecos, null, null, null));
        }

        foreach (var p in b.Pieces)
        {
            string part = string.IsNullOrEmpty(p.Part) ? PartLabelOf(p.Name) : p.Part;
            decosByHost.TryGetValue(part, out var pDecos);
            rows.Add(MakeEquipRow(part, p.Name, "armors", p.Name, p.Slot,
                pDecos ?? new List<EquipDecoData>(), FindPiece(p.Name), null, null));
        }

        string charmName = ParseSavedCharmName(b);
        if (charmName != "—")
        {
            var c = db.Charms.FirstOrDefault(x => x.Name == charmName);
            rows.Add(MakeEquipRow("护石", charmName, "charms", charmName,
                "—", Array.Empty<EquipDecoData>(), null, null, c));
        }
        return rows;
    }

    private static string PillSkillName(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        int i = text.IndexOf(" Lv", StringComparison.Ordinal);
        if (i < 0) i = text.IndexOf(" +", StringComparison.Ordinal);
        return (i > 0 ? text.Substring(0, i) : text).Trim();
    }

    private static int ParseIntAfter(string text, string marker)
    {
        int i = text.IndexOf(marker, StringComparison.Ordinal);
        if (i < 0) return 0;
        int p = i + marker.Length;
        int n = 0;
        while (p < text.Length && char.IsDigit(text[p])) { n = n * 10 + (text[p] - '0'); p++; }
        return n;
    }

    private static IReadOnlyList<SkillRow> BuildSavedSkillRows(SavedBuild b)
    {
        if (b.SkillSnapshots.Count > 0)
        {
            var saved = new List<SkillRow>(b.SkillSnapshots.Count);
            foreach (var s in b.SkillSnapshots)
            {
                int boxes = Math.Clamp(Math.Max(Math.Max(s.MaxLevel, s.Level), s.Target), 1, 10);
                var pips = new List<PipDot>(boxes);
                for (int i = 1; i <= boxes; i++) pips.Add(new PipDot { Filled = i <= s.Level });
                string lvText = s.IsGoal && s.Target > 0 && !s.Met
                    ? $"等级 {s.Level}/{s.Target}"
                    : $"等级 {s.Level}";
                saved.Add(new SkillRow
                {
                    Name = s.Name,
                    Initial = s.Name.Length > 0 ? s.Name.Substring(0, 1) : "?",
                    IconBrush = SkillBrush(s.Name),
                    Level = s.Level,
                    MaxLevel = boxes,
                    Target = s.Target,
                    Met = s.Met,
                    IsGoal = s.IsGoal,
                    IsSetBonus = s.IsSetBonus,
                    LevelText = lvText,
                    TipText = s.Tip,
                    Pips = pips,
                });
            }
            return saved;
        }

        // 旧已存方案没有技能行快照：从旧徽章文本里拼回等级与目标
        var order = new List<string>();
        var acc = new Dictionary<string, (int Lv, int Target, bool Met, bool Set)>(StringComparer.Ordinal);

        void Touch(string name, bool set = false)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (!acc.TryGetValue(name, out var v))
            {
                v = (0, 0, true, set);
                order.Add(name);
            }
            if (set) v.Set = true;
            acc[name] = v;
        }

        foreach (var p in b.GearPills)
        {
            string n = PillSkillName(p.Text);
            if (n.Length == 0) continue;
            Touch(n, p.SetBonus);
            var v = acc[n];
            v.Lv = Math.Max(v.Lv, ParseIntAfter(p.Text, "Lv"));
            if (!p.Met) v.Met = false;
            acc[n] = v;
        }
        foreach (var p in b.DecoPills)
        {
            string n = PillSkillName(p.Text);
            if (n.Length == 0) continue;
            Touch(n);
            var v = acc[n];
            v.Lv += ParseIntAfter(p.Text, "+");
            acc[n] = v;
        }
        foreach (var p in b.MissPills)
        {
            string n = PillSkillName(p.Text);
            if (n.Length == 0) continue;
            Touch(n, p.SetBonus);
            var v = acc[n];
            int slash = p.Text.IndexOf('/');
            if (slash > 0 && int.TryParse(p.Text.AsSpan(slash + 1), out int tgt)) v.Target = tgt;
            v.Met = false;
            acc[n] = v;
        }
        foreach (var p in b.ExtraPills)
        {
            string n = PillSkillName(p.Text);
            if (n.Length == 0) continue;
            Touch(n, p.SetBonus);
            var v = acc[n];
            int lv = ParseIntAfter(p.Text, "+");
            if (lv > v.Lv) v.Lv = lv;
            acc[n] = v;
        }

        var rows = new List<SkillRow>();
        foreach (string n in order)
        {
            var v = acc[n];
            int max = SkillMaxLevelOf(n, v.Target, v.Lv, v.Set, null);
            int lv = Math.Min(v.Lv, max);
            rows.Add(MakeSkillRow(n, lv, max, v.Target, v.Met && lv >= v.Target, true, v.Set,
                $"目标 Lv{v.Target}（旧已存方案回退展示）"));
        }
        return rows;
    }

    private static LoadoutCard ToCard(SavedBuild b, int rank = 1, bool forLibrary = false)
    {
        var equipRows = BuildSavedEquipRows(b);
        return new LoadoutCard
        {
            RankText = forLibrary ? b.Name : $"#{rank}",
            ShowSaveButton = !forLibrary,
            BadgeText = b.Badge,
            AltTag = b.AltTag,
            FullyMet = b.FullyMet,
            TopMet = b.FullyMet,
            MetaText = b.Meta,
            CharmText = b.Charm,
            WeaponName = b.Weapon ?? "",
            CharmName = ParseSavedCharmName(b),
            Pieces = b.Pieces.Select(p => new PieceRow
            {
                PartCn = p.Part, Name = p.Name, SlotText = p.Slot, SkillText = p.Skill, SetTag = p.SetTag,
                Piece = FindPiece(p.Name),
            }).ToList(),
            Decos = b.Decos.Select(d =>
            {
                // 新存档直接记了珠子本名；旧存档没有这个字段，从 Text「珠子名 · 加成」里取前半段
                string iconName = string.IsNullOrEmpty(d.IconName) ? d.Text.Split(" · ")[0] : d.IconName;
                return new DecoLine
                {
                    HostName = d.Host, Text = d.Text,
                    IconName = iconName,
                    SlotLevel = d.SlotLevel,
                    Info = DecorationCatalog.LookupName(iconName),
                };
            }).ToList(),
            EquipRows = equipRows,
            SkillRows = BuildSavedSkillRows(b),
            GearPills = b.GearPills.Select(ToPill).ToList(),
            DecoPills = b.DecoPills.Select(ToPill).ToList(),
            MissPills = b.MissPills.Select(ToPill).ToList(),
            ExtraPills = b.ExtraPills.Select(ToPill).ToList(),
            BonusText = b.Bonus,
            SlotText = b.Slot,
            EmptySlotText = b.EmptySlot,
            HasEmptySlot = equipRows.Any(r => r.Slots.Any(s => s.IsEmpty)),
            SourceText = b.Source,
            CapText = b.Cap,
        };
    }

    private static SkillPill ToPill(SavedPill p) => new()
    {
        Text = p.Text, Met = p.Met, Miss = p.Miss, IsSetBonus = p.SetBonus,
    };

    /// <summary>落盘（失败只提示，不影响当前界面状态）。</summary>
    private void Persist()
    {
        _store.Presets = Presets.ToList();
        _store.Builds = Builds.ToList();
        string? err = LoadoutStore.Save(_store);
        if (err != null) SummaryText = "配置保存失败：" + err;
    }

    // ═════════ 基础设施 ═════════

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name);
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
