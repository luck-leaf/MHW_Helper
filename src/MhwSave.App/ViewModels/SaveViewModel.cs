using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using MhwSave.Core;
namespace MhwSave.App.ViewModels;
/// <summary>左侧导航项。</summary>
public sealed class NavItem
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Icon { get; init; } = "";
    public string Badge { get; init; } = "";
    // 「未实现」之类的小标签
    public bool IsReady
    {
        get;
        init;
    }
}
/// <summary>角色槽选择按钮。</summary>
public sealed class SlotCard : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private bool _isCurrent;
    /// <summary>是否是全局生效的那个目标角色（首页 / 珠子库存 / 配装计算都跟着它走）。</summary>
    public bool IsCurrent
    {
        get => _isCurrent;
        set
        {
            if (_isCurrent == value) return;
            _isCurrent = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCurrent)));
        }
    }
    public int Number
    {
        get;
        init;
    }
    public string Title { get; init; } = "";
    public string Name { get; init; } = "";
    public string RankText { get; init; } = "";
    public string ZeniText { get; init; } = "";
    public string ResearchText { get; init; } = "";
    public string PlaytimeText { get; init; } = "";
    public string StateText { get; init; } = "";
    // 卡片骨架用的「不带标签」值（金币 / 研究点 / 时长 / 珠子·素材·道具种数）
    public string ZeniValue { get; init; } = "";
    public string ResearchValue { get; init; } = "";
    public string PlaytimeValue { get; init; } = "";
    public string DecoText { get; init; } = "";
    public string MaterialText { get; init; } = "";
    public string ItemText { get; init; } = "";
    public string InventoryText { get; init; } = "";
    public bool IsEmpty
    {
        get;
        init;
    }
    public override string ToString() => Title;
}
/// <summary>珠子表格的一行。</summary>
public sealed class DecoRow
{
    public string Name { get; init; } = "";
    public string IdText { get; init; } = "";
    public string SlotText { get; init; } = "";
    public string SkillsText { get; init; } = "";
    public string QtyText { get; init; } = "";
    /// <summary>珠子图标键（IconProvider.Key("decos", 名称)），由 AsyncIcon 后台解码。</summary>
    public string IconKey { get; init; } = "";
    /// <summary>名字去掉「【N】」后缀：槽位已用孔位图标表达，不再重复。</summary>
    public string DisplayName { get; init; } = "";
    /// <summary>镶嵌孔位图标键（1–4 级）；无槽为空。</summary>
    public IReadOnlyList<string> SlotIcons { get; init; } = Array.Empty<string>();
    public bool HasSlots => SlotIcons.Count > 0;
    public bool NoSlots => SlotIcons.Count == 0;
    /// <summary>词条（带配色六边形图标）。</summary>
    public IReadOnlyList<DecoSkillChip> Skills { get; init; } = Array.Empty<DecoSkillChip>();
    public bool HasSkills => Skills.Count > 0;
    public int Quantity
    {
        get;
        init;
    }
    public bool Mapped
    {
        get;
        init;
    }
    /// <summary>槽位等级（1–4）；未识别的珠子记 0，筛「无槽」用。</summary>
    public int Slot
    {
        get;
        init;
    }
    /// <summary>这颗珠子提供的词条名（1–2 个），筛选「词条」时按它匹配。</summary>
    public IReadOnlyList<string> SkillNames { get; init; } = Array.Empty<string>();
    public int SkillCount => SkillNames.Count;
    /// <summary>稀有度文字（百科珠子卡片底部用，珠子库存卡不显示）。</summary>
    public string RarityText { get; init; } = "";
}
public sealed class RegionRow
{
    public string Name { get; init; } = "";
    public string RangeText { get; init; } = "";
    public string ChecksumText { get; init; } = "";
    public string ZeroText { get; init; } = "";
    public bool Ok
    {
        get;
        init;
    }
}
/// <summary>数据库页顶部的统计徽章。</summary>
public sealed class DbStatChip
{
    public string Label { get; init; } = "";
    public string Value { get; init; } = "";
}
/// <summary>筛选下拉里的一个选项。「全部」的 Value 为 null。</summary>
public sealed class DbFilterOption
{
    public string Text { get; init; } = "";
    public object? Value
    {
        get;
        init;
    }
    public override string ToString() => Text;
}
/// <summary>/// 数据库页的一个筛选维度（稀有度 / 武器种类 / 孔位 …）。/// 每个 Tab 的筛选器由 SaveViewModel.RebuildDbFilters 按需重建，/// 选中项一变就回调刷新表格。/// </summary>
public sealed class DbFilter : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public ObservableCollection<DbFilterOption> Options
    {
        get;
    }
    = new();
    private DbFilterOption? _selected;
    public DbFilterOption? Selected
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value)) return;
            _selected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected)));
            Changed?.Invoke();
        }
    }
    public object? Value => _selected?.Value;
    public bool IsActive => _selected?.Value != null;
    public Action? Changed;
}
/// <summary>库存页珠子卡上的一条词条：按配色六边形 + 名 + 等级。</summary>
public sealed class DecoSkillChip
{
    public string Name { get; init; } = "";
    public string LvText { get; init; } = "";
    public string IconKey { get; init; } = "";
}
/// <summary>数据库页的珠子行（与库存页区分：这里展示全部珠子）。</summary>
public sealed class DbDecoRow
{
    public string Name { get; init; } = "";
    public string SlotText { get; init; } = "";
    public string SkillsText { get; init; } = "";
    public string RarityText { get; init; } = "";
    public string IdText { get; init; } = "";
    /// <summary>原始珠子资料，行点击开详情时直接用，免得再按名字反查。</summary>
    public DecorationCatalog.DecoInfo? Info
    {
        get;
        init;
    }
}
public sealed partial class SaveViewModel : INotifyPropertyChanged, IDbSortHost
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<NavItem> Nav
    {
        get;
    }
    = new();
    public ObservableCollection<SlotCard> Slots
    {
        get;
    }
    = new();
    /// <summary>过滤后的珠子（数据层；界面用的是按行分块的 <see cref="DecoCardRows"/>）。</summary>
    public BulkObservableCollection<DecoRow> DecoRows
    {
        get;
    }
    = new();
    /// <summary>珠子库存页的虚拟化行集合（每行若干张卡，外层 ListBox 只实例化可见行）。</summary>
    public BulkObservableCollection<DbCardRow<DecoRow>> DecoCardRows
    {
        get;
    }
    = new();
    private readonly List<DecoRow> _decoFilteredRows = new();
    private int _decoInventoryPerRow = 5;
    private double _decoCardWidth = 176;
    public double DecoCardWidth
    {
        get => _decoCardWidth;
        private set
        {
            if (Math.Abs(value - _decoCardWidth) < 0.5) return;
            _decoCardWidth = value;
            OnPropertyChanged(nameof(DecoCardWidth));
            OnPropertyChanged(nameof(DecoCardHeight));
        }
    }
    public double DecoCardHeight => Math.Round(DecoCardWidth * 112.0 / 176.0);
    /// <summary>窗口宽度变化时按可用宽度决定每行几张、卡宽多少，并只重新分块（不重建卡片）。</summary>
    public void ResizeDecoInventory(double availWidth)
    {
        if (availWidth < 220 || double.IsNaN(availWidth)) return;
        const double gap = 9;
        int perRow = Math.Clamp((int)Math.Floor((availWidth + gap) / (176 + gap)), 2, 12);
        double width = Math.Clamp(Math.Floor((availWidth + gap) / perRow) - gap, 176, 250);
        bool changed = perRow != _decoInventoryPerRow || Math.Abs(width - DecoCardWidth) >= 0.5;
        _decoInventoryPerRow = perRow;
        DecoCardWidth = width;
        if (changed && _decoFilteredRows.Count > 0)
            DecoCardRows.ReplaceAll(DbCardRowBuilder.Chunk(_decoFilteredRows, _decoInventoryPerRow));
    }
    public ObservableCollection<RegionRow> Regions
    {
        get;
    }
    = new();
    /// <summary>配装计算页（独立 VM，跟随当前选中角色）。</summary>
    public LoadoutViewModel Loadout
    {
        get;
    }
    = new();
    /// <summary>怪物 HUD 页（独立 VM：只读轮询游戏进程内存）。</summary>
    public MonsterHudViewModel Hud
    {
        get;
    }
    = new();
    /// <summary>装备幻化页（独立 VM：读写游戏进程里的 5 个外观值，不写存档文件）。</summary>
    public CostumeArmorViewModel Costume
    {
        get;
    }
    = new();
    private MhwSaveFile? _save;
    public SaveViewModel()
    {
        Nav.Add(new NavItem
        {
            Key = "save",
            Title = "存档与角色",
            Icon = "👤",
            IsReady = true
        }
        );
        Nav.Add(new NavItem
        {
            Key = "deco",
            Title = "珠子库存",
            Icon = "💎",
            IsReady = true
        }
        );
        Nav.Add(new NavItem
        {
            Key = "db",
            Title = "百科",
            Icon = "📚",
            IsReady = true
        }
        );
        Nav.Add(new NavItem
        {
            Key = "loadout",
            Title = "配装计算",
            Icon = "🧩",
            IsReady = true
        }
        );
        Nav.Add(new NavItem
        {
            Key = "hud",
            Title = "怪物 HUD",
            Icon = "🎯",
            IsReady = true
        }
        );
        Nav.Add(new NavItem
        {
            Key = "costume",
            Title = "装备幻化",
            Icon = "✨",
            IsReady = true
        }
        );
        Nav.Add(new NavItem
        {
            Key = "mods",
            Title = "Mod 管理",
            Icon = "📦",
            Badge = "未实现"
        }
        );
        Nav.Add(new NavItem
        {
            Key = "settings",
            Title = "设置",
            Icon = "⚙",
            Badge = "未实现"
        }
        );
        // 百科页数据在第一次进入「百科」时再构建，避免启动时白拼 300+ 张卡片/筛选器
    }
    // ───────── 导航 ─────────
    private bool _dbLoaded;
    private void EnsureDbLoaded()
    {
        if (_dbLoaded) return;
        _dbLoaded = true;
        RebuildDbFilters();
        RefreshDatabase();
    }
    private string _page = "save";
    public string Page
    {
        get => _page;
        private set
        {
            if (_page == value) return;
            _page = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsSavePage));
            OnPropertyChanged(nameof(IsDecoPage));
            OnPropertyChanged(nameof(IsDbPage));
            OnPropertyChanged(nameof(IsLoadoutPage));
            OnPropertyChanged(nameof(IsHudPage));
            OnPropertyChanged(nameof(IsCostumePage));
            OnPropertyChanged(nameof(IsPlaceholder));
            if (value == "db") EnsureDbLoaded();
            Hud.SetActive(value == "hud");
            OnPropertyChanged(nameof(PageTitle));
            OnPropertyChanged(nameof(PageSubtitle));
        }
    }
    public bool IsSavePage => Page == "save";
    public bool IsDecoPage => Page == "deco";
    public bool IsDbPage => Page == "db";
    public bool IsLoadoutPage => Page == "loadout";
    public bool IsHudPage => Page == "hud";
    public bool IsCostumePage => Page == "costume";
    public bool IsPlaceholder => Page is "mods" or "settings";
    public string PageTitle => Page switch
    {
        "save" => "存档与角色",
        "deco" => "珠子库存",
        "db" => "百科",
        "loadout" => "配装计算",
        "hud" => "怪物 HUD",
        "costume" => "装备幻化",
        "mods" => "Mod 管理",
        "settings" => "设置",
        _ => "",
    }
    ;
    public string PageSubtitle => Page switch
    {
        "save" => "先选定角色槽，再看该角色的数据",
        "deco" => "所选角色目前持有的装饰品，按数量排序",
        "db" => "装备 / 珠子 / 词条 / 怪物 / 地区 的离线全量数据",
        "loadout" => "根据珠子与素材，反推能做的最佳配装",
        "hud" => "只读读取游戏进程，实时显示地图内大型怪物血量、可捕捉线与弱点属性",
        "costume" => "给头、胸、腕、腰、腿换外观：搜索选择后写入游戏内存，不改存档文件",
        "mods" => "mod 安装、启用、冲突检测与回滚",
        "settings" => "渲染模式、存档路径、数据源",
        _ => "",
    }
    ;
    public void Navigate(string key) => Page = key;
    // ───────── 角色选择 ─────────
    private SlotCard? _selectedSlot;
    public SlotCard? SelectedSlot
    {
        get => _selectedSlot;
        set
        {
            if (ReferenceEquals(_selectedSlot, value)) return;
            _selectedSlot = value;
            // 全局只有一个「当前目标」，槽卡上的角标跟着它走
            foreach (var s in Slots) s.IsCurrent = ReferenceEquals(s, value);
            RebuildDecoRows();
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelected));
            OnPropertyChanged(nameof(SelectedInventoryText));
            OnPropertyChanged(nameof(CurrentTargetLine));
            OnPropertyChanged(nameof(CurrentTargetName));
            OnPropertyChanged(nameof(CurrentTargetRank));
            OnPropertyChanged(nameof(CurrentTargetDetail));
            Loadout.SetContext(_save, _selectedSlot?.Number ?? -1);
            Costume.SetCharacter(_selectedSlot?.Number ?? 0, _selectedSlot?.Name ?? "");
        }
    }
    public bool HasSelected => _selectedSlot != null;
    /// <summary>侧边栏 / 珠子页 / 配装页共用的「当前目标」一行字。</summary>
    public string CurrentTargetLine => _selectedSlot == null ? "未选择存档" : $"{_selectedSlot.Name} · {_selectedSlot.RankText}";
    /// <summary>「当前目标」的名字（侧边栏窄栏里单独一行，避免 · 拼在一起被折行）。</summary>
    public string CurrentTargetName => _selectedSlot == null ? "未选择存档" : _selectedSlot.Name;
    /// <summary>「当前目标」的等级行。</summary>
    public string CurrentTargetRank => _selectedSlot == null ? "" : _selectedSlot.RankText;
    /// <summary>「当前目标」的补充说明（库存规模），没选时给操作指引。</summary>
    public string CurrentTargetDetail => _selectedSlot == null ? "到「存档与角色」页选一个角色槽" : $"珠子 {_decoSpeciesText}";
    public string SelectedInventoryText => _selectedSlot == null ? "打开存档后，这里显示角色与库存规模" : $"{_selectedSlot.Name} · 珠子 {_decoSpeciesText} · 素材 {_materialCountText} · 道具 {_itemCountText}";
    private string _decoSpeciesText = "0 种";
    private string _materialCountText = "0 种";
    private string _itemCountText = "0 种";
    private string _decoSummary = "打开存档后显示";
    public string DecoSummary
    {
        get => _decoSummary;
        private set => Set(ref _decoSummary, value);
    }
    // ───────── 珠子库存搜索 ─────────
    private readonly List<DecoRow> _allDecoRows = new();
    private int _decoTotalPieces;
    /// <summary>当前角色珠子总颗数（骨架里「共 592 颗」那一段）。</summary>
    public string DecoTotalText => _decoTotalPieces <= 0 ? "" : $"共 {_decoTotalPieces} 颗";
    private int _decoMappedKinds;
    private string _decoBaseSummary = "打开存档后显示";
    private string _decoKeyword = "";
    /// <summary>库存搜索词：空格分隔的多个词需同时命中；匹配珠子名、词条、ID、槽位。</summary>
    public string DecoKeyword
    {
        get => _decoKeyword;
        set
        {
            if (_decoKeyword == value) return;
            _decoKeyword = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasDecoFilter));
            OnPropertyChanged(nameof(IsDecoSearchEmpty));
            ApplyDecoFilter();
        }
    }
    public bool HasDecoFilter => !string.IsNullOrWhiteSpace(_decoKeyword) || IsDecoFilterActive;
    public bool IsDecoSearchEmpty => string.IsNullOrEmpty(_decoKeyword);
    // ───────── 珠子库存筛选器：槽位 / 词条数 / 词条名 ─────────
    // 选项由当前角色的库存现算（只列真的有的槽位和词条），换角色就重建。
    public ObservableCollection<DbFilter> DecoFilters
    {
        get;
    }
    = new();
    private DbFilter? _decoSlotFilter;
    private DbFilter? _decoSkillCountFilter;
    private DbFilter? _decoSkillNameFilter;
    public bool HasDecoFilters => DecoFilters.Count > 0;
    private bool IsDecoFilterActive => (_decoSlotFilter?.IsActive ?? false) || (_decoSkillCountFilter?.IsActive ?? false) || (_decoSkillNameFilter?.IsActive ?? false);
    /// <summary>列表为空时展示空状态（区分「本来就没有」和「被筛掉了」）。</summary>
    public bool ShowDecoEmptyState => _allDecoRows.Count > 0 && _decoFilteredRows.Count == 0;
    public string DecoEmptyTitle => HasDecoFilter ? "没有找到匹配的珠子" : "这个角色没有珠子";
    public string DecoEmptyHint => HasDecoFilter ? "换一个槽位 / 词条数 / 词条条件，或点搜索框右侧的 ✕ 清空全部筛选" : "换一个角色槽看看，或确认存档是否读的是正确账号";
    /// <summary>清空搜索词 + 三个筛选，回到完整库存。</summary>
    public void ClearDecoKeyword()
    {
        _decoKeyword = "";
        OnPropertyChanged(nameof(DecoKeyword));
        OnPropertyChanged(nameof(IsDecoSearchEmpty));
        foreach (var f in DecoFilters)
        {
            if (f.Options.Count > 0) f.Selected = f.Options[0];
        }
        ApplyDecoFilter();
    }
    private void RebuildDecoFilters()
    {
        DecoFilters.Clear();
        _decoSlotFilter = null;
        _decoSkillCountFilter = null;
        _decoSkillNameFilter = null;
        if (_allDecoRows.Count > 0)
        {
            // 槽位：库存里出现的等级才列出来
            var slotFilter = new DbFilter
            {
                Key = "slot",
                Label = "槽位"
            }
            ;
            slotFilter.Options.Add(new DbFilterOption
            {
                Text = "全部",
                Value = null
            }
            );
            foreach (var s in _allDecoRows.Where(r => r.Slot > 0).Select(r => r.Slot).Distinct().OrderBy(x => x)) slotFilter.Options.Add(new DbFilterOption
            {
                Text = $"【{s}】",
                Value = s
            }
            );
            if (_allDecoRows.Any(r => r.Slot == 0)) slotFilter.Options.Add(new DbFilterOption
            {
                Text = "无槽",
                Value = 0
            }
            );
            _decoSlotFilter = slotFilter;
            // 词条数：1 条 / 2 条这种
            var countFilter = new DbFilter
            {
                Key = "skills",
                Label = "词条数"
            }
            ;
            countFilter.Options.Add(new DbFilterOption
            {
                Text = "全部",
                Value = null
            }
            );
            foreach (var c in _allDecoRows.Select(r => r.SkillCount).Distinct().OrderBy(x => x)) countFilter.Options.Add(new DbFilterOption
            {
                Text = c == 0 ? "无词条" : $"{c} 条",
                Value = c
            }
            );
            _decoSkillCountFilter = countFilter;
            // 词条名：按库存颗数从多到少，常用的排前面
            var nameFilter = new DbFilter
            {
                Key = "skill",
                Label = "词条"
            }
            ;
            nameFilter.Options.Add(new DbFilterOption
            {
                Text = "全部",
                Value = null
            }
            );
            foreach (var g in _allDecoRows.SelectMany(r => r.SkillNames.Select(n => (Name: n, Qty: r.Quantity))).GroupBy(x => x.Name, StringComparer.Ordinal).OrderByDescending(g => g.Sum(x => x.Qty)).ThenBy(g => g.Key, StringComparer.Ordinal)) nameFilter.Options.Add(new DbFilterOption
            {
                Text = $"{g.Key}（{g.Sum(x => x.Qty)} 颗）",
                Value = g.Key,
            }
            );
            _decoSkillNameFilter = nameFilter;
            foreach (var f in new[] {
                slotFilter, countFilter, nameFilter }
            )
            {
                if (f.Options.Count <= 1) continue;
                // 只有「全部」就不必占位置
                f.Selected = f.Options[0];
                f.Changed = ApplyDecoFilter;
                DecoFilters.Add(f);
            }
        }
        OnPropertyChanged(nameof(HasDecoFilters));
        OnPropertyChanged(nameof(HasDecoFilter));
    }
    private void ApplyDecoFilter()
    {
        string[] terms = _decoKeyword.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        IEnumerable<DecoRow> src = _allDecoRows;
        if (_decoSlotFilter?.Value is int slot) src = src.Where(r => r.Slot == slot);
        if (_decoSkillCountFilter?.Value is int count) src = src.Where(r => r.SkillCount == count);
        if (_decoSkillNameFilter?.Value is string skill) src = src.Where(r => r.SkillNames.Contains(skill));
        if (terms.Length > 0) src = src.Where(r => terms.All(t => MatchDeco(r, t)));
        int hits = 0, pieces = 0;
        _decoFilteredRows.Clear();
        foreach (var r in src)
        {
            _decoFilteredRows.Add(r);
            hits++;
            pieces += r.Quantity;
        }
        DecoRows.ReplaceAll(_decoFilteredRows);
        DecoCardRows.ReplaceAll(DbCardRowBuilder.Chunk(_decoFilteredRows, _decoInventoryPerRow));
        bool filtering = terms.Length > 0 || IsDecoFilterActive;
        if (_allDecoRows.Count == 0 || !filtering)
        {
            DecoSummary = _decoBaseSummary;
            NotifyDecoFilterState();
            return;
        }
        DecoSummary = hits == 0 ? $"没有匹配的珠子 · 库存 {_allDecoRows.Count} 种 / {_decoTotalPieces} 颗" : $"命中 {hits} 种 / {pieces} 颗（库存 {_allDecoRows.Count} 种 / {_decoTotalPieces} 颗）";
        NotifyDecoFilterState();
    }
    private void NotifyDecoFilterState()
    {
        OnPropertyChanged(nameof(ShowDecoEmptyState));
        OnPropertyChanged(nameof(DecoEmptyTitle));
        OnPropertyChanged(nameof(DecoEmptyHint));
        OnPropertyChanged(nameof(HasDecoFilter));
    }
    /// <summary>
    /// 按文字套筛选：`slot:4,count:2,skill:攻击`。
    /// 供启动参数与自动化验收用，界面上还是点下拉。
    /// </summary>
    public void SetDecoFilterFromText(string spec)
    {
        if (string.IsNullOrWhiteSpace(spec)) return;
        foreach (var part in spec.Split(new[] {
            ',', ';', '，' }
        , StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split(new[] {
                ':', '=' }
            , 2, StringSplitOptions.TrimEntries);
            if (kv.Length < 2) continue;
            var filter = kv[0].ToLowerInvariant() switch
            {
                "slot" or "槽位" => _decoSlotFilter,
                "count" or "counts" or "skills" or "词条数" => _decoSkillCountFilter,
                "skill" or "词条" => _decoSkillNameFilter,
                _ => null,
            }
            ;
            if (filter == null) continue;
            string want = kv[1];
            DbFilterOption? hit = int.TryParse(want, out int num) ? filter.Options.FirstOrDefault(o => o.Value is int v && v == num) : filter.Options.FirstOrDefault(o => o.Value is string s && s == want);
            if (hit != null) filter.Selected = hit;
        }
    }
    /// <summary>
    /// 单个词的匹配规则：
    /// 纯数字且 1–4 → 视为技能等级（Lv2）或槽位（【2】）；纯数字更长 → 视为珠子 ID 前缀；
    /// 其他 → 匹配珠子名与词条。
    /// </summary>
    private static bool MatchDeco(DecoRow r, string term)
    {
        if (term.All(char.IsDigit))
        {
            if (term.Length == 1 && int.TryParse(term, out int lv))
            {
                return r.SkillsText.Contains($"Lv{lv}", StringComparison.OrdinalIgnoreCase) || r.SlotText.Contains($"【{lv}】", StringComparison.OrdinalIgnoreCase);
            }
            return r.IdText.StartsWith(term, StringComparison.OrdinalIgnoreCase);
        }
        return r.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || r.SkillsText.Contains(term, StringComparison.OrdinalIgnoreCase);
    }
    // ───────── 文件信息 ─────────
    private string _filePath = "";
    public string FilePath
    {
        get => _filePath;
        private set => Set(ref _filePath, value);
    }
    private string _accountText = "—";
    public string AccountText
    {
        get => _accountText;
        private set => Set(ref _accountText, value);
    }
    private string _sizeText = "—";
    public string SizeText
    {
        get => _sizeText;
        private set => Set(ref _sizeText, value);
    }
    private string _hashText = "—";
    public string HashText
    {
        get => _hashText;
        private set => Set(ref _hashText, value);
    }
    private string _statusText = "拖入 SAVEDATA1000 或点击“打开存档”";
    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }
    private string _renderText = RenderModeConfig.Describe();
    public string RenderText
    {
        get => _renderText;
        private set => Set(ref _renderText, value);
    }
    public void RefreshRender() => RenderText = RenderModeConfig.Describe();
    private bool _hasData;
    public bool HasData
    {
        get => _hasData;
        private set => Set(ref _hasData, value);
    }
    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name);
    }
    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    /// <summary>上一次成功读取的存档指纹（文件长度 + 修改时间）：刷的时候用它判断存档到底有没有变。</summary>
    private (long Length, long Ticks) _saveStamp;
    private string _refreshNote = "";
    /// <summary>
    /// 刷新结果一行字（页头刷新按钮旁边显示）：存档有没有变、变了哪几个数。
    /// 空字符串时整行不占位，避免页头右半边被挤。
    /// </summary>
    public string RefreshNote
    {
        get => _refreshNote;
        private set
        {
            Set(ref _refreshNote, value);
            OnPropertyChanged(nameof(HasRefreshNote));
        }
    }
    public bool HasRefreshNote => !string.IsNullOrEmpty(_refreshNote);
    private static (long Length, long Ticks) StampOf(string path)
    {
        var fi = new FileInfo(path);
        return fi.Exists ? (fi.Length, fi.LastWriteTimeUtc.Ticks) : (0, 0);
    }
    /// <summary>当前选中角色的「HR/MR · 珠子 N 种/M 颗」，刷新前后比这个就知道差在哪。</summary>
    private string DescribeCurrentSlot()
    {
        var slot = _save == null || _selectedSlot == null ? null : _save.Slots.FirstOrDefault(s => s.SlotNumber == _selectedSlot.Number);
        if (slot == null) return "";
        return $"HR{slot.HunterRank}/MR{slot.MasterRank} · 珠子 {slot.Box.Decorations.Count} 种/{slot.Box.TotalDecorationCount} 颗";
    }
    private static string DiffOf(string before, string after)
    {
        if (string.IsNullOrEmpty(after)) return "";
        if (string.IsNullOrEmpty(before)) return after;
        if (before == after) return "数值没变（可能只是又存了一次档）";
        var a = before.Split(" · ");
        var b = after.Split(" · ");
        var diffs = new List<string>();
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++) if (a[i] != b[i]) diffs.Add($"{b[i]}（上次 {a[i]}）");
        return diffs.Count > 0 ? string.Join(" · ", diffs) : after;
    }
    /// <summary>
    /// 读一遍存档。程序可以一直开着，游戏里存过档就调这个再读一次（页头「刷新存档」/ F5）。
    /// 刷新时：保留上次选中的角色槽、记下存档变没变、变了就让过期的配装结果作废。
    /// </summary>
    public void Load(string path)
    {
        // 没找到存档（自动搜索失败 / 手选取消）不是错误，给一句能照做的中文提示就行
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            _save = null;
            HasData = false;
            Slots.Clear();
            DecoRows.Clear();
            DecoCardRows.Clear();
            _decoFilteredRows.Clear();
            Regions.Clear();
            SelectedSlot = null;
            _saveStamp = default;
            RefreshNote = "";
            StatusText = string.IsNullOrWhiteSpace(path) ? "还没打开存档 —— 点右上角「打开存档…」选 SAVEDATA1000" : "这个路径下没有 SAVEDATA1000 —— 点右上角「打开存档…」重选";
            return;
        }
        string before = DescribeCurrentSlot();
        int keepSlot = _selectedSlot?.Number ?? -1;
        var stamp = StampOf(path);
        bool firstLoad = _saveStamp == default;
        bool changed = !firstLoad && stamp != _saveStamp;
        try
        {
            var save = MhwSaveFile.Load(path);
            _save = save;
            FilePath = save.FilePath;
            AccountText = $"{save.AccountId}（SteamID {save.SteamId}）";
            SizeText = $"{save.Data.Length:N0} 字节";
            HashText = save.HashValid ? "SHA-1 校验通过" : "SHA-1 不匹配";
            Slots.Clear();
            foreach (var slot in save.Slots)
            {
                Slots.Add(new SlotCard
                {
                    Number = slot.SlotNumber,
                    Title = slot.IsEmpty ? $"角色槽 {slot.SlotNumber}" : slot.DisplayName,
                    Name = slot.DisplayName,
                    RankText = slot.IsEmpty ? "—" : $"HR {slot.HunterRank} / MR {slot.MasterRank}",
                    ZeniText = slot.IsEmpty ? "—" : $"金币 {slot.Zeni:N0}",
                    ResearchText = slot.IsEmpty ? "—" : $"研究点 {slot.ResearchPoints:N0}",
                    PlaytimeText = slot.IsEmpty ? "—" : slot.PlaytimeText,
                    StateText = slot.IsEmpty ? "空槽" : "有角色",
                    ZeniValue = slot.IsEmpty ? "—" : slot.Zeni.ToString("N0"),
                    ResearchValue = slot.IsEmpty ? "—" : slot.ResearchPoints.ToString("N0"),
                    PlaytimeValue = slot.IsEmpty ? "—" : slot.PlaytimeText,
                    DecoText = slot.IsEmpty ? "—" : $"{slot.Box.Decorations.Count} 种",
                    MaterialText = slot.IsEmpty ? "—" : $"{slot.Box.Materials.Count} 种",
                    ItemText = slot.IsEmpty ? "—" : $"{slot.Box.Items.Count} 种",
                    IsEmpty = slot.IsEmpty,
                }
                );
            }
            Regions.Clear();
            foreach (var r in save.Regions)
            {
                Regions.Add(new RegionRow
                {
                    Name = r.Region.Slot == 3 ? "系统区" : $"角色槽 {r.Region.Slot}",
                    RangeText = $"0x{r.Region.Offset:X} · {r.Region.Length:N0} B",
                    ChecksumText = r.ChecksumValid ? "校验通过" : "校验失败",
                    ZeroText = $"空白 {r.ZeroRatio:P1}",
                    Ok = r.ChecksumValid,
                }
                );
            }
            // 刷新时先认上次选中的那个槽；槽被删了，再退回「时长最长（最可能正在玩）」
            var pick = save.Slots.FirstOrDefault(s => !s.IsEmpty && s.SlotNumber == keepSlot) ?? save.Slots.Where(s => !s.IsEmpty).OrderByDescending(s => s.PlaytimeSeconds).FirstOrDefault();
            SelectedSlot = pick == null ? Slots.FirstOrDefault() : Slots.FirstOrDefault(s => s.Number == pick.SlotNumber);
            int valid = save.Regions.Count(r => r.ChecksumValid);
            StatusText = $"已解密并解析：{valid}/{save.Regions.Count} 个区间校验通过 · " + $"{save.Slots.Count(s => !s.IsEmpty)} 个角色 · 全程只读";
            HasData = true;
            _saveStamp = stamp;
            if (firstLoad)
            {
                RefreshNote = "";
            }
            else if (!changed)
            {
                RefreshNote = $"存档没有变化 · {DateTime.Now:HH:mm:ss} 重新读了一次";
            }
            else
            {
                RefreshNote = $"存档已更新 · {DiffOf(before, DescribeCurrentSlot())}";
                Loadout.InvalidateResults("存档刚刷新过，旧方案按老库存算的 —— 重新点「开始计算」");
            }
        }
        catch (Exception ex)
        {
            // 游戏可能正在写这个文件（存档是一整块被替换的）。已经有数据就别把界面清空，
            // 保留上一次的解析结果，只报一句「这次没读到」。
            if (_save != null && HasData)
            {
                RefreshNote = "这次没读到 · 存档可能正在被游戏写入，过几秒再刷";
                StatusText = "刷新失败：" + ex.Message;
                return;
            }
            _save = null;
            StatusText = "解析失败：" + ex.Message;
            HasData = false;
            Slots.Clear();
            DecoRows.Clear();
            DecoCardRows.Clear();
            _decoFilteredRows.Clear();
            Regions.Clear();
            SelectedSlot = null;
            _saveStamp = default;
            RefreshNote = "";
        }
    }
    private void RebuildDecoRows()
    {
        _allDecoRows.Clear();
        DecoRows.Clear();
        DecoCardRows.Clear();
        _decoFilteredRows.Clear();
        _decoTotalPieces = 0;
        var slot = _selectedSlot == null || _save == null ? null : _save.Slots.FirstOrDefault(s => s.SlotNumber == _selectedSlot.Number);
        if (slot == null)
        {
            _decoBaseSummary = "未选择角色";
            DecoSummary = _decoBaseSummary;
            _decoSpeciesText = _materialCountText = _itemCountText = "—";
            RebuildDecoFilters();
            OnPropertyChanged(nameof(SelectedInventoryText));
            OnPropertyChanged(nameof(CurrentTargetDetail));
            OnPropertyChanged(nameof(DecoTotalText));
            return;
        }
        var box = slot.Box;
        _decoSpeciesText = $"{box.Decorations.Count} 种";
        _materialCountText = $"{box.Materials.Count} 种";
        _itemCountText = $"{box.Items.Count} 种";
        _decoTotalPieces = box.TotalDecorationCount;
        OnPropertyChanged(nameof(SelectedInventoryText));
        OnPropertyChanged(nameof(CurrentTargetDetail));
        OnPropertyChanged(nameof(DecoTotalText));
        foreach (var d in box.DecorationsByQuantity())
        {
            var info = DecorationCatalog.Lookup(d.ItemId);
            _allDecoRows.Add(new DecoRow
            {
                Name = info == null ? (d.ItemId >= DecorationCatalog.IdRange.Min - 400 && d.ItemId <= DecorationCatalog.IdRange.Max ? $"未知装饰品 #{d.ItemId}" : $"非装饰品物品 #{d.ItemId}") : info.NameCn,
                IdText = d.ItemId.ToString(),
                SlotText = info == null || info.Slot == 0 ? "—" : $"【{info.Slot}】",
                Slot = info?.Slot ?? 0,
                SkillNames = info == null ? Array.Empty<string>() : info.Skills.Select(s => s.Name).Distinct(StringComparer.Ordinal).ToArray(),
                SkillsText = info == null ? "名称待映射" : (info.Skills.Count == 0 ? "—" : string.Join(" / ", info.Skills.Select(s => $"{s.Name} Lv{s.Level}"))),
                QtyText = d.Quantity.ToString(),
                Quantity = (int)d.Quantity,
                Mapped = info != null,
                IconKey = info == null ? "" : IconProvider.Key("decos", info.NameCn),
                DisplayName = info == null
                    ? (d.ItemId >= DecorationCatalog.IdRange.Min - 400 && d.ItemId <= DecorationCatalog.IdRange.Max ? $"未知装饰品 #{d.ItemId}" : $"非装饰品物品 #{d.ItemId}")
                    : System.Text.RegularExpressions.Regex.Replace(info.NameCn, @"【\d+】$", ""),
                SlotIcons = info == null || info.Slot < 1
                    ? Array.Empty<string>()
                    : new[] { IconProvider.SlotKey(info.Slot) }.Where(k => k.Length > 0).ToArray(),
                Skills = info == null
                    ? Array.Empty<DecoSkillChip>()
                    : info.Skills.Select(k => new DecoSkillChip
                    {
                        Name = k.Name,
                        LvText = $"Lv{k.Level}",
                        IconKey = IconProvider.SkillKey(k.Name),
                    }).ToArray(),
            }
            );
        }
        int mapped = _allDecoRows.Count(r => r.Mapped);
        _decoMappedKinds = mapped;
        _decoBaseSummary = mapped == _allDecoRows.Count ? $"{_allDecoRows.Count} 种 / 共 {box.TotalDecorationCount} 颗 · 名称与词条全部解析" : $"{_allDecoRows.Count} 种 / 共 {box.TotalDecorationCount} 颗 · 其中 {mapped} 种已识别，" + $"{_allDecoRows.Count - mapped} 种不在装饰品表内（可能不是珠子）";
        RebuildDecoFilters();
        ApplyDecoFilter();
    }
    // ═════════ 数据库页 ═════════
    // 这十个集合的成员每次筛选/排序都整批换掉，所以用 BulkObservableCollection：
    // 一次 Reset 通知，而不是几千次 Add（逐条 Add 在 3124 行的表上实测能卡 1.4 秒）。
    public BulkObservableCollection<DbStatChip> DbStats
    {
        get;
    }
    = new();
    public BulkObservableCollection<ArmorSetDto> DbArmors
    {
        get;
    }
    = new();
    /// <summary>当前筛选/排序后的套装卡（窗口尺寸变化时只重新分块，不重建卡片）。</summary>
    private List<ArmorSetCard> _armorSetCards = new();
    /// <summary>卡片对象按 DTO 缓存：搜索/切筛选只重新挑子集与分块，不重新拼每张卡里的图标和词条。</summary>
    private readonly Dictionary<ArmorSetDto, ArmorSetCard> _armorSetCardCache = new();
    private readonly Dictionary<ArmorPieceDto, ArmorPieceCard> _armorPieceCardCache = new();
    private readonly Dictionary<SkillDto, DbSkillCard> _dbSkillCardCache = new();
    private readonly Dictionary<MonsterDto, DbMonsterCard> _dbMonsterCardCache = new();
    private int _armorCardPerRow = 3;
    private double _armorCardWidth = 308;
    /// <summary>窗口尺寸变化后按新的列数与卡宽重新排布套装卡（宽度差太小就不折腾）。</summary>
    public void RechunkArmorCards(int perRow, double cardWidth)
    {
        if (_armorSetCards.Count == 0) return;
        if ((perRow == _armorCardPerRow && Math.Abs(cardWidth - _armorCardWidth) < 10) || cardWidth < 200) return;
        _armorCardPerRow = perRow;
        _armorCardWidth = cardWidth;
        DbArmorSetCards.ReplaceAll(ArmorSetCardBuilder.Chunk(_armorSetCards, perRow, cardWidth));
    }
    /// <summary>百科「防具套装」的卡片网格（每行 3 张卡，虚拟化列表把它当普通行来渲染）。</summary>
    public BulkObservableCollection<ArmorSetCardRow> DbArmorSetCards
    {
        get;
    }
    = new();
    /// <summary>百科「防具单件」的卡片网格（与套装卡同一套虚拟化行渲染）。</summary>
    public BulkObservableCollection<ArmorPieceCardRow> DbArmorPieceCards { get; } = new();
    private List<ArmorPieceCard> _armorPieceCards = new();
    private int _pieceCardPerRow = 3;
    private double _pieceCardWidth = 300;
    /// <summary>窗口尺寸变化后按新的列数与卡宽重排单件卡（宽度差太小就不折腾）。</summary>
    public void RechunkArmorPieceCards(int perRow, double cardWidth)
    {
        if (_armorPieceCards.Count == 0) return;
        if ((perRow == _pieceCardPerRow && Math.Abs(cardWidth - _pieceCardWidth) < 10) || cardWidth < 200) return;
        _pieceCardPerRow = perRow;
        _pieceCardWidth = cardWidth;
        DbArmorPieceCards.ReplaceAll(ArmorPieceCardBuilder.Chunk(_armorPieceCards, perRow, cardWidth));
    }
    public BulkObservableCollection<ArmorPieceDto> DbArmorPieces
    {
        get;
    }
    = new();
    public BulkObservableCollection<WeaponDto> DbWeapons
    {
        get;
    }
    = new();
    public BulkObservableCollection<CharmDto> DbCharms
    {
        get;
    }
    = new();
    public BulkObservableCollection<DbDecoRow> DbDecos
    {
        get;
    }
    = new();
    public BulkObservableCollection<SkillDto> DbSkills
    {
        get;
    }
    = new();
    public BulkObservableCollection<MonsterDto> DbMonsters
    {
        get;
    }
    = new();
    public BulkObservableCollection<LocationDto> DbLocations
    {
        get;
    }
    = new();
    public BulkObservableCollection<LayeredSetDto> DbLayered
    {
        get;
    }
    = new();
    /// <summary>素材（道具）表：来自 kiranico 的 1118 条，带获取途径与用途。</summary>
    public BulkObservableCollection<ItemDto> DbItems
    {
        get;
    }
    = new();
    /// <summary>右侧详情面板（点表格任意一行打开）。</summary>
    public DetailViewModel Detail
    {
        get;
    }
    = new();
    private string _dbKeyword = "";
    public string DbKeyword
    {
        get => _dbKeyword;
        set
        {
            if (_dbKeyword == value) return;
            _dbKeyword = value;
            OnPropertyChanged();
            RefreshDatabase();
        }
    }
    private int _dbTabIndex;
    public int DbTabIndex
    {
        get => _dbTabIndex;
        set
        {
            if (_dbTabIndex == value) return;
            _dbTabIndex = value;
            OnPropertyChanged();
            RebuildDbFilters();
            RefreshDatabase();
        }
    }
    /// <summary>当前 Tab 的筛选维度（0~2 个下拉）。切换 Tab 时整组重建。</summary>
    public ObservableCollection<DbFilter> DbFilters
    {
        get;
    }
    = new();
    public bool HasDbFilters => DbFilters.Count > 0;
    /// <summary>重建筛选器期间不触发刷新，避免建到一半就按空筛选跑一遍。</summary>
    private bool _suppressFilterRefresh;
    private string _dbCountText = "";
    public string DbCountText
    {
        get => _dbCountText;
        private set => Set(ref _dbCountText, value);
    }
    private string _dbSourceText = "";
    public string DbSourceText
    {
        get => _dbSourceText;
        private set => Set(ref _dbSourceText, value);
    }
    // ───────── 排序（每个 Tab 各记一份，切回来还是原来的顺序）─────────
    private readonly Dictionary<int, DbSortState> _sortStates = new();
    public DbSortState CurrentDbSort => _sortStates.TryGetValue(DbTabIndex, out var s) ? s : DbSortState.None;
    /// <summary>
    /// 列头点击：换成别的列 → 降序（「从高到低」是最常见的诉求）；
    /// 同一列再点 → 升序；第三次 → 回到该表的默认顺序。
    /// </summary>
    public DbSortState ToggleDbSort(string key)
    {
        var cur = CurrentDbSort;
        DbSortState next = cur.Key != key ? new DbSortState(key, true) : (cur.Desc ? new DbSortState(key, false) : DbSortState.None);
        _sortStates[DbTabIndex] = next;
        RefreshDatabase();
        return next;
    }
    /// <summary>直接指定排序（启动参数 / 截图用）。</summary>
    public void SetDbSort(string key, bool desc = true)
    {
        _sortStates[DbTabIndex] = new DbSortState(key, desc);
        RefreshDatabase();
    }
    /// <summary>升/降序都排完之后按名称兜底，保证同值时顺序稳定（否则每次刷新都在抖）。</summary>
    private static IEnumerable<T> Pick<T>(IEnumerable<T> src, bool desc, Func<T, double> value, Func<T, string> then)
    {
        var ordered = desc ? src.OrderByDescending(value) : src.OrderBy(value);
        return ordered.ThenBy(then, StringComparer.Ordinal);
    }
    /// <summary>计数条上的排序说明，如「攻击 ↓」。</summary>
    private static string SortLabel(int tab, string key) => key switch
    {
        "rarity" => "稀有度",
        "defense" => tab == 0 ? "防御合计" : "防御",
        "attack" => "攻击",
        "element" => "属性值",
        "affinity" => "会心",
        "slot" => tab == 4 ? "孔位" : "槽位",
        "maxslot" => tab == 1 ? "最大槽" : "最高槽",
        "id" => "ID",
        "maxlv" => "上限",
        "ranks" => "分级数",
        "danger" => "危险度",
        "hp" => "血量",
        "skill" => tab == 0 ? "技能合计" : "技能等级",
        "skills" => "技能数",
        "pieces" => "件数",
        "areas" => "区域数",
        "parts" => "部位数",
        _ => key,
    }
    ;
    /// <summary>
    /// 按当前 Tab 重建筛选器。每个 Tab 给 1~4 个维度，优先挑「数据本来就分成几类」的列，
    /// 选项从数据里实际出现的值生成（没有的稀有度不列出来），「全部」永远是第一项。
    /// </summary>
    public void RebuildDbFilters()
    {
        if (_suppressFilterRefresh) return;
        _suppressFilterRefresh = true;
        try
        {
            DbFilters.Clear();
            var db = MhwDatabase.Current;
            switch (DbTabIndex)
            {
                case 0: // 防具套装
                    AddNumberFilter("rarity", "稀有度", db.ArmorSets.Select(s => s.Rarity), v => $"R{v}");
                    AddChoiceFilter("bonus", "套装技能", new[]                    {
                    new DbFilterOption {
                        Text = "有套装技能", Value = "has" }
                    ,                        new DbFilterOption {
                        Text = "无套装技能", Value = "none" }
                    ,                    }
                    );
                    AddChoiceFilter("def", "防御档", new[]                    {
                    new DbFilterOption {
                        Text = "600 以下", Value = "lt600" }
                    ,                        new DbFilterOption {
                        Text = "600–799", Value = "600to799" }
                    ,                        new DbFilterOption {
                        Text = "800 以上", Value = "gte800" }
                    ,                    }
                    );
                    break;
                case 1: // 防具单件
                    AddNumberFilter("rarity", "稀有度", db.AllArmorPieces.Select(p => p.Rarity), v => $"R{v}");
                    AddTextFilter("part", "部位", db.AllArmorPieces.Select(p => p.PartCn), PartOrder);
                    // 单件有一孔都没有的，0 也要能选，所以用 Choice
                    AddChoiceFilter("maxslot", "最大槽", new[]                    {
                    new DbFilterOption {
                        Text = "无槽", Value = -1 }
                    ,                        new DbFilterOption {
                        Text = "1 级槽", Value = 1 }
                    ,                        new DbFilterOption {
                        Text = "2 级槽", Value = 2 }
                    ,                        new DbFilterOption {
                        Text = "3 级槽", Value = 3 }
                    ,                    }
                    );
                    AddChoiceFilter("pbonus", "套装技能", new[]                    {
                    new DbFilterOption {
                        Text = "有套装技能", Value = "has" }
                    ,                        new DbFilterOption {
                        Text = "无套装技能", Value = "none" }
                    ,                    }
                    );
                    break;
                case 2: // 武器
                    AddTextFilter("type", "武器种类", db.Weapons.Select(w => w.TypeCn), WeaponTypeOrder, allowAll: false);
                    AddNumberFilter("rarity", "稀有度", db.Weapons.Select(w => w.Rarity), v => $"R{v}");
                    AddTextFilter("element", "属性", db.Weapons.Select(w => w.ElementName), ElementOrder);
                    // 「无槽」也是有效分类（1372 把），所以不能用 AddNumberFilter —— 它会把 0 滤掉
                    AddChoiceFilter("maxslot", "最高槽", new[]                    {
                    new DbFilterOption {
                        Text = "无槽", Value = -1 }
                    ,                        new DbFilterOption {
                        Text = "1 级槽", Value = 1 }
                    ,                        new DbFilterOption {
                        Text = "2 级槽", Value = 2 }
                    ,                        new DbFilterOption {
                        Text = "3 级槽", Value = 3 }
                    ,                        new DbFilterOption {
                        Text = "4 级槽", Value = 4 }
                    ,                    }
                    );
                    break;
                case 3: // 护石
                    AddNumberFilter("rarity", "稀有度", db.Charms.Select(c => c.Rarity), v => $"R{v}");
                    AddNumberFilter("skills", "技能数", db.Charms.Select(c => c.SkillCount), v => $"{v} 个技能", ascending: true);
                    break;
                case 4: // 珠子
                    AddNumberFilter("slot", "孔位", db.Decorations.Where(d => d.Slot > 0).Select(d => d.Slot), v => $"{v} 级孔", ascending: true);
                    AddNumberFilter("rarity", "稀有度", db.Decorations.Select(d => d.Rarity), v => $"R{v}");
                    AddNumberFilter("skills", "词条数", db.Decorations.Select(d => d.SkillCount), v => $"{v} 词条", ascending: true);
                    break;
                case 5: // 素材（kiranico 道具表）
                    AddNumberFilter("rarity", "稀有度", db.Items.Select(i => i.Rarity), v => $"R{v}");
                    AddChoiceFilter("src", "主要来源", new[]                    {
                    new DbFilterOption {
                        Text = "采集为主", Value = "gather" }
                    ,                        new DbFilterOption {
                        Text = "怪物为主", Value = "monster" }
                    ,                        new DbFilterOption {
                        Text = "任务为主", Value = "quest" }
                    ,                        new DbFilterOption {
                        Text = "随从为主", Value = "tailrider" }
                    ,                    }
                    );
                    AddChoiceFilter("use", "用途", new[]                    {
                    new DbFilterOption {
                        Text = "造武器", Value = "weapon" }
                    ,                        new DbFilterOption {
                        Text = "造防具", Value = "armor" }
                    ,                        new DbFilterOption {
                        Text = "造护石", Value = "charm" }
                    ,                        new DbFilterOption {
                        Text = "无用途", Value = "none" }
                    ,                    }
                    );
                    break;
                case 6: // 词条
                    AddChoiceFilter("kind", "类型", new[]                    {
                    new DbFilterOption {
                        Text = "常规词条", Value = "normal" }
                    ,                        new DbFilterOption {
                        Text = "套装词条", Value = "series" }
                    ,                    }
                    );
                    AddNumberFilter("maxlv", "上限", db.Skills.Select(s => s.MaxLevel), v => $"Lv{v}", ascending: true);
                    break;
                case 7: // 怪物
                    AddChoiceFilter("size", "体型", new[]                    {
                    new DbFilterOption {
                        Text = "大型", Value = "large" }
                    ,                        new DbFilterOption {
                        Text = "小型", Value = "small" }
                    ,                        new DbFilterOption {
                        Text = "聚魔之地", Value = "guiding" }
                    ,                    }
                    );
                    AddNumberFilter("danger", "危险度", db.Monsters.Select(m => m.DangerValue), v => $"{v}★", ascending: true);
                    AddTextFilter("species", "物种", db.Monsters.Select(m => m.Species), SpeciesOrder);
                    break;
                case 8: // 地区：按规模分档（聚魔之地、斗技场的「区域数」是特殊值，不能直接拿来筛）
                    AddChoiceFilter("scale", "规模", new[]                    {
                    new DbFilterOption {
                        Text = "1–2 区", Value = "small" }
                    ,                        new DbFilterOption {
                        Text = "3–4 区", Value = "mid" }
                    ,                        new DbFilterOption {
                        Text = "5 区以上", Value = "large" }
                    ,                    }
                    );
                    break;
                case 9: // 外观套装
                    AddNumberFilter("rarity", "稀有度", db.Layered.Select(l => l.Rarity), v => $"R{v}");
                    AddNumberFilter("pieces", "件数", db.Layered.Select(l => l.PieceCount), v => $"{v} 件", ascending: true);
                    break;
            }
        }
        finally
        {
            _suppressFilterRefresh = false;
        }
        OnPropertyChanged(nameof(HasDbFilters));
    }
    private void AddNumberFilter(string key, string label, IEnumerable<int> values, Func<int, string> text, bool ascending = false)
    {
        var nums = values.Where(v => v > 0).Distinct().ToList();
        if (nums.Count <= 1) return;
        var filter = new DbFilter
        {
            Key = key,
            Label = label
        }
        ;
        filter.Options.Add(new DbFilterOption
        {
            Text = "全部",
            Value = null
        }
        );
        foreach (int v in ascending ? nums.OrderBy(x => x) : nums.OrderByDescending(x => x))
        {
            filter.Options.Add(new DbFilterOption
            {
                Text = text(v),
                Value = v
            }
            );
        }
        AttachFilter(filter);
    }
    /// <summary>防具部位的固定顺序：头/胸/腕/腰/腿。</summary>
    private static readonly string[] PartOrder = {
        "头", "胸", "腕", "腰", "腿" }
    ;
    /// <summary>武器种类的下拉顺序：按游戏里的武器树顺序，而不是数据文件里的乱序。</summary>
    private static readonly string[] WeaponTypeOrder =    {
        "大剑", "太刀", "片手剑", "双剑", "大锤", "狩猎笛", "长枪",        "铳枪", "斩斧", "盾斧", "操虫棍", "轻弩炮", "重弩炮", "弓",    }
    ;
    /// <summary>属性下拉的顺序：先五种属性、再三种异常、最后爆破与无属性。</summary>
    private static readonly string[] ElementOrder =    {
        "火", "水", "雷", "冰", "龙", "毒", "麻痹", "睡眠", "爆破", "无",    }
    ;
    /// <summary>物种下拉的顺序：常见大型种的顺序，没有的自动跳过。</summary>
    private static readonly string[] SpeciesOrder =    {
        "飞龙种", "鸟龙种", "兽龙种", "牙龙种", "牙兽种", "鱼龙种", "古龙种", "遗存种",    }
    ;
    private void AddTextFilter(string key, string label, IEnumerable<string> values, string[]? preferOrder = null, bool allowAll = true)
    {
        var texts = values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().ToList();
        if (texts.Count <= 1) return;
        if (preferOrder != null)
        {
            texts = texts.Select(v => (Text: v, Rank: Array.IndexOf(preferOrder, v))).OrderBy(x => x.Rank < 0 ? int.MaxValue : x.Rank).ThenBy(x => x.Text, StringComparer.Ordinal).Select(x => x.Text).ToList();
        }
        var filter = new DbFilter
        {
            Key = key,
            Label = label
        }
        ;
        if (allowAll) filter.Options.Add(new DbFilterOption
        {
            Text = "全部",
            Value = null
        }
        );
        foreach (var v in texts)
        {
            filter.Options.Add(new DbFilterOption
            {
                Text = v,
                Value = v
            }
            );
        }
        AttachFilter(filter);
    }
    private void AddChoiceFilter(string key, string label, IReadOnlyList<DbFilterOption> choices)
    {
        if (choices.Count == 0) return;
        var filter = new DbFilter
        {
            Key = key,
            Label = label
        }
        ;
        filter.Options.Add(new DbFilterOption
        {
            Text = "全部",
            Value = null
        }
        );
        foreach (var c in choices)
        {
            filter.Options.Add(c);
        }
        AttachFilter(filter);
    }
    private void AttachFilter(DbFilter filter)
    {
        // 先选「全部」再挂回调，避免建表阶段触发一次多余刷新
        filter.Selected = filter.Options[0];
        filter.Changed = () =>
        {
            if (_suppressFilterRefresh) return;
            RefreshDatabase();
        }
        ;
        DbFilters.Add(filter);
    }
    private object? ActiveFilterValue(string key) => DbFilters.FirstOrDefault(f => f.Key == key && f.IsActive)?.Value;
    private int? NumberFilter(string key) => ActiveFilterValue(key) is int v ? v : null;
    private string? TextFilter(string key) => ActiveFilterValue(key) as string;
    public void RefreshDatabase()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var db = MhwDatabase.Current;
        string q = DbKeyword.Trim();
        bool Hit(params string?[] fields) => q.Length == 0 || fields.Any(f => f != null && f.Contains(q, StringComparison.OrdinalIgnoreCase));
        int? fRarity = NumberFilter("rarity");
        int? fSlot = NumberFilter("slot");
        int? fMaxLv = NumberFilter("maxlv");
        int? fMaxSlot = NumberFilter("maxslot");
        int? fSkillCnt = NumberFilter("skills");
        int? fDanger = NumberFilter("danger");
        int? fPieces = NumberFilter("pieces");
        string? fType = TextFilter("type");
        string? fKind = TextFilter("kind");
        string? fSize = TextFilter("size");
        string? fBonus = TextFilter("bonus");
        string? fDef = TextFilter("def");
        string? fElement = TextFilter("element");
        string? fSpecies = TextFilter("species");
        string? fScale = TextFilter("scale");
        string? fPart = TextFilter("part");
        string? fPBonus = TextFilter("pbonus");
        string? fSrc = TextFilter("src");
        string? fUse = TextFilter("use");
        var sort = CurrentDbSort;
        DbStats.ReplaceAll(new[]        {
            new DbStatChip {
                Label = "防具套装", Value = db.ArmorSets.Count.ToString() }
            ,            new DbStatChip {
                Label = "装备件", Value = db.AllArmorPieces.Count.ToString() }
            ,            new DbStatChip {
                Label = "武器", Value = db.Weapons.Count.ToString() }
            ,            new DbStatChip {
                Label = "护石", Value = db.Charms.Count.ToString() }
            ,            new DbStatChip {
                Label = "珠子", Value = db.Decorations.Count.ToString() }
            ,            new DbStatChip {
                Label = "素材", Value = db.Items.Count.ToString() }
            ,            new DbStatChip {
                Label = "词条", Value = db.Skills.Count.ToString() }
            ,            new DbStatChip {
                Label = "怪物", Value = db.Monsters.Count.ToString() }
            ,            new DbStatChip {
                Label = "地区", Value = db.Locations.Count.ToString() }
            ,            new DbStatChip {
                Label = "外观套装", Value = db.Layered.Count.ToString() }
            ,        }
        );
        // ── 防具套装 ──
        if (DbTabIndex == 0)
        {
            var rows = db.ArmorSets.Where(s => (fRarity is null || s.Rarity == fRarity) && (fBonus is null || (fBonus == "has") == db.SetBonusBySetId.ContainsKey(s.Id)) && PassDefBucket(s.DefenseSum, fDef) && Hit(s.SearchBlob));
            rows = sort.Key switch
            {
                "rarity" => Pick(rows, sort.Desc, s => s.Rarity, s => s.Name),
                "defense" => Pick(rows, sort.Desc, s => s.DefenseSum, s => s.Name),
                "skill" => Pick(rows, sort.Desc, s => s.SkillLevelSum, s => s.Name),
                "pieces" => Pick(rows, sort.Desc, s => s.PieceCount, s => s.Name),
                _ => rows.OrderByDescending(s => s.Rarity).ThenBy(s => s.Name),
            }
            ;
            var list = rows.ToList();
            DbArmors.ReplaceAll(list);
            _armorSetCards = list.Select(s => GetArmorSetCard(s, db)).ToList();
            DbArmorSetCards.ReplaceAll(ArmorSetCardBuilder.Chunk(_armorSetCards, _armorCardPerRow, _armorCardWidth));
        }
        // ── 防具单件 ──
        if (DbTabIndex == 1)
        {
            var rows = db.AllArmorPieces.Where(p => (fRarity is null || p.Rarity == fRarity) && (fPart is null || p.PartCn == fPart) && (fMaxSlot is null || (fMaxSlot < 0 ? p.MaxSlot == 0 : p.MaxSlot == fMaxSlot)) && (fPBonus is null || (fPBonus == "has") == !string.IsNullOrEmpty(p.BonusSlug)) && Hit(p.SearchBlob));
            rows = sort.Key switch
            {
                "rarity" => Pick(rows, sort.Desc, p => p.Rarity, p => p.Name),
                "defense" => Pick(rows, sort.Desc, p => p.Defense, p => p.Name),
                "maxslot" => Pick(rows, sort.Desc, p => p.MaxSlot, p => p.Name),
                "skill" => Pick(rows, sort.Desc, p => p.SkillLevelSum, p => p.Name),
                _ => rows.OrderByDescending(p => p.Rarity).ThenByDescending(p => p.Defense).ThenBy(p => p.Name),
            }
            ;
            var list = rows.ToList();
            DbArmorPieces.ReplaceAll(list);
            _armorPieceCards = list.Select(GetArmorPieceCard).ToList();
            DbArmorPieceCards.ReplaceAll(ArmorPieceCardBuilder.Chunk(_armorPieceCards, _pieceCardPerRow, _pieceCardWidth));
        }
        // ── 武器 ──
        if (DbTabIndex == 2)
        {
            var rows = db.Weapons.Where(w => (fType is null || w.TypeCn == fType) && (fRarity is null || w.Rarity == fRarity) && (fElement is null || w.ElementName == fElement) && (fMaxSlot is null || (fMaxSlot < 0 ? w.MaxSlot == 0 : w.MaxSlot == fMaxSlot)) && Hit(w.Name, w.TypeCn, w.Slug, w.Note));
            rows = sort.Key switch
            {
                "rarity" => Pick(rows, sort.Desc, w => w.Rarity, w => w.Name),
                "attack" => Pick(rows, sort.Desc, w => w.Attack, w => w.Name),
                "element" => Pick(rows, sort.Desc, w => w.ElementValue, w => w.Name),
                "affinity" => Pick(rows, sort.Desc, w => w.Affinity, w => w.Name),
                "maxslot" => Pick(rows, sort.Desc, w => w.MaxSlot, w => w.Name),
                _ => rows.OrderByDescending(w => w.Rarity).ThenByDescending(w => w.Attack),
            }
            ;
            DbWeapons.ReplaceAll(rows);
            // 派生树也跟着筛选走：命中的武器正常亮度，没命中的压暗
            ApplyWeaponFilter(rows.Select(r => r.Name));
        }
        // ── 护石 ──
        if (DbTabIndex == 3)
        {
            var rows = db.Charms.Where(c => HasChineseName(c.Name) && (fRarity is null || c.Rarity == fRarity) && (fSkillCnt is null || c.SkillCount == fSkillCnt) && Hit(c.Name, c.SkillText, c.Slug));
            rows = sort.Key switch
            {
                "rarity" => Pick(rows, sort.Desc, c => c.Rarity, c => c.Name),
                "skill" => Pick(rows, sort.Desc, c => c.SkillLevelSum, c => c.Name),
                "skills" => Pick(rows, sort.Desc, c => c.SkillCount, c => c.Name),
                _ => rows.OrderByDescending(c => c.Rarity).ThenBy(c => c.Name),
            }
            ;
            var list = rows.ToList();
            DbCharms.ReplaceAll(list);
            SetDbCharmCards(BuildDbCharmCards(list, db));
        }
        // ── 珠子 ──
        if (DbTabIndex == 4)
        {
            var rows = db.Decorations.Where(d => (fSlot is null || d.Slot == fSlot) && (fRarity is null || d.Rarity == fRarity) && (fSkillCnt is null || d.SkillCount == fSkillCnt) && Hit(d.NameCn, d.NameEn, string.Join("/", d.Skills.Select(s => s.Name))));
            rows = sort.Key switch
            {
                "slot" => Pick(rows, sort.Desc, d => d.Slot, d => d.NameCn),
                "rarity" => Pick(rows, sort.Desc, d => d.Rarity, d => d.NameCn),
                "skills" => Pick(rows, sort.Desc, d => d.SkillCount, d => d.NameCn),
                "id" => Pick(rows, sort.Desc, d => d.Id, d => d.NameCn),
                _ => rows.OrderBy(d => d.Id),
            }
            ;
            // 卡片版：和珠子库存页同一套卡面（图标 + 名字 + 右上孔位 + 词条 + 稀有/ID）
            var list = rows.ToList();
            SetDbDecoCards(list.Select(BuildDbDecoCard).ToList());
            DbDecos.ReplaceAll(list.Select(d => new DbDecoRow
            {
                Name = d.NameCn,
                SlotText = d.Slot == 0 ? "—" : $"【{d.Slot}】",
                SkillsText = d.Skills.Count == 0 ? "—" : string.Join(" / ", d.Skills.Select(s => $"{s.Name} Lv{s.Level}")),
                RarityText = d.Rarity == 0 ? "—" : $"R{d.Rarity}",
                IdText = d.Id.ToString(),
                Info = d,
            }
            ));
        }
        // ── 素材（kiranico 道具表）──
        if (DbTabIndex == 5)
        {
            var rows = db.Items.Where(i => (fRarity is null || i.Rarity == fRarity) && (fSrc is null || i.PrimarySource == fSrc) && (fUse is null || (fUse switch
            {
                "weapon" => i.WeaponUseCount > 0,
                "armor" => i.ArmorUseCount > 0,
                "charm" => i.CharmUseCount > 0,
                "none" => i.Uses.Count == 0,
                _ => true,
            }
            )) && Hit(i.SearchBlob) && !IsPlaceholderItem(i));
            rows = sort.Key switch
            {
                "rarity" => Pick(rows, sort.Desc, i => i.Rarity, i => i.Name),
                "sell" => Pick(rows, sort.Desc, i => i.Sell, i => i.Name),
                "uses" => Pick(rows, sort.Desc, i => i.UseCount, i => i.Name),
                "drops" => Pick(rows, sort.Desc, i => i.Drops.Count, i => i.Name),
                _ => rows.OrderByDescending(i => i.Rarity).ThenBy(i => i.Name, StringComparer.Ordinal),
            }
            ;
            var list = rows.ToList();
            DbItems.ReplaceAll(list);
            SetDbItemCards(list);
        }
        // ── 词条 ──
        if (DbTabIndex == 6)
        {
            var rows = db.Skills.Where(s => (fKind is null || (fKind == "series" ? s.IsSeries : !s.IsSeries)) && (fMaxLv is null || s.MaxLevel == fMaxLv) && (Hit(s.Name, s.Desc, s.Slug, s.Series == "1" ? "套装 系列" : null) || s.Ranks.Any(r => Hit(r.Text))));
            rows = sort.Key switch
            {
                "maxlv" => Pick(rows, sort.Desc, s => s.MaxLevel, s => s.Name),
                "ranks" => Pick(rows, sort.Desc, s => s.Ranks.Count, s => s.Name),
                "id" => Pick(rows, sort.Desc, s => s.Id, s => s.Name),
                _ => rows.OrderBy(s => s.Id),
            }
            ;
            var list = rows.ToList();
            DbSkills.ReplaceAll(list);
            SetDbSkillCards(list.Select(GetDbSkillCard).ToList());
        }
        // ── 怪物 ──
        if (DbTabIndex == 7)
        {
            var rows = db.Monsters.Where(m => (fSize is null || m.Size == fSize) && (fDanger is null || m.DangerValue == fDanger) && (fSpecies is null || m.Species == fSpecies) && Hit(m.Name, m.Species, m.Slug, m.HabitatText));
            rows = sort.Key switch
            {
                "danger" => Pick(rows, sort.Desc, m => m.DangerValue, m => m.Name),
                "hp" => Pick(rows, sort.Desc, m => m.MaxHp, m => m.Name),
                "parts" => Pick(rows, sort.Desc, m => m.PartCount, m => m.Name),
                _ => rows.OrderBy(m => m.Size == "large" ? 0 : m.Size == "guiding" ? 1 : 2).ThenBy(m => m.Id),
            }
            ;
            var list = rows.ToList();
            DbMonsters.ReplaceAll(list);
            SetDbMonsterCards(list.Select(GetDbMonsterCard).ToList());
        }
        // ── 地区 ──
        if (DbTabIndex == 8)
        {
            var rows = db.Locations.Where(l => PassAreaBucket(l.Areas, fScale) && Hit(l.Name, l.Slug, l.CampText));
            rows = sort.Key switch
            {
                "areas" => Pick(rows, sort.Desc, l => l.Areas, l => l.Name),
                _ => rows.OrderBy(l => l.Id),
            }
            ;
            DbLocations.ReplaceAll(rows);
        }
        // ── 外观套装 ──
        if (DbTabIndex == 9)
        {
            var rows = db.Layered.Where(l => (fRarity is null || l.Rarity == fRarity) && (fPieces is null || l.PieceCount == fPieces) && Hit(l.Name, l.Slug, l.PieceText));
            rows = sort.Key switch
            {
                "rarity" => Pick(rows, sort.Desc, l => l.Rarity, l => l.Name),
                "pieces" => Pick(rows, sort.Desc, l => l.PieceCount, l => l.Name),
                _ => rows.OrderBy(l => l.Id),
            }
            ;
            DbLayered.ReplaceAll(rows);
        }
        int count = DbTabIndex switch
        {
            0 => DbArmors.Count,
            1 => DbArmorPieces.Count,
            2 => DbWeapons.Count,
            3 => DbCharms.Count,
            4 => DbDecos.Count,
            5 => DbItems.Count,
            6 => DbSkills.Count,
            7 => DbMonsters.Count,
            8 => DbLocations.Count,
            _ => DbLayered.Count
        }
        ;
        var conditions = new List<string>();
        if (q.Length > 0) conditions.Add($"“{q}”");
        int activeFilters = DbFilters.Count(f => f.IsActive);
        if (activeFilters > 0) conditions.Add($"{activeFilters} 项筛选");
        if (sort.Key != null) conditions.Add($"{SortLabel(DbTabIndex, sort.Key)} {(sort.Desc ? "↓" : "↑")}");
        DbCountText = conditions.Count == 0 ? $"共 {count} 条" : $"{string.Join(" + ", conditions)} · {count} 条";
        DbSourceText = db.LoadError.Length > 0 ? "百科加载失败：" + db.LoadError : "";
        sw.Stop();
        LastRefreshInfo = $"Tab {DbTabIndex} · {count} 行 · {sw.Elapsed.TotalMilliseconds:F1} ms";
    }

    private ArmorSetCard GetArmorSetCard(ArmorSetDto s, MhwDatabase db)
    {
        if (!_armorSetCardCache.TryGetValue(s, out var card))
        {
            card = ArmorSetCardBuilder.BuildCard(s, db);
            _armorSetCardCache[s] = card;
        }
        return card;
    }

    private ArmorPieceCard GetArmorPieceCard(ArmorPieceDto p)
    {
        if (!_armorPieceCardCache.TryGetValue(p, out var card))
        {
            card = ArmorPieceCardBuilder.Build(p);
            _armorPieceCardCache[p] = card;
        }
        return card;
    }

    private DbSkillCard GetDbSkillCard(SkillDto s)
    {
        if (!_dbSkillCardCache.TryGetValue(s, out var card))
        {
            card = DbSkillCard.Build(s);
            _dbSkillCardCache[s] = card;
        }
        return card;
    }

    private DbMonsterCard GetDbMonsterCard(MonsterDto m)
    {
        if (!_dbMonsterCardCache.TryGetValue(m, out var card))
        {
            card = DbMonsterCard.Build(m);
            _dbMonsterCardCache[m] = card;
        }
        return card;
    }
    /// <summary>最近一次数据库刷新的耗时描述（启动参数 --diag 时写进诊断文件）。</summary>
    public string LastRefreshInfo
    {
        get;
        private set;
    }
    = "";
    /// <summary>防具「防御档」筛选：600 以下 / 600–799 / 800 以上（五件合计）。</summary>
    private static bool PassDefBucket(int defense, string? bucket) => bucket switch
    {
        "lt600" => defense < 600,
        "600to799" => defense >= 600 && defense < 800,
        "gte800" => defense >= 800,
        _ => true,
    }
    ;
    /// <summary>地区「规模」筛选：普通地图按区域数 1–2 / 3–4 / 5+ 分档。</summary>
    private static bool PassAreaBucket(int areas, string? bucket) => bucket switch
    {
        "small" => areas <= 2,
        "mid" => areas is 3 or 4,
        "large" => areas >= 5,
        _ => true,
    }
    ;
    /// <summary>在本机 Steam userdata 下找最新修改的 MHW 存档。</summary>
    public static string? FindDefaultSave()
    {
        var roots = new List<string>();
        foreach (var drive in new[] {
            "C:", "D:", "E:", "F:" }
        )
        {
            string root = drive + @"\steam\userdata";
            if (Directory.Exists(root)) roots.Add(root);
            string root2 = drive + @"\Steam\userdata";
            if (Directory.Exists(root2)) roots.Add(root2);
            string pf = drive + @"\Program Files (x86)\Steam\userdata";
            if (Directory.Exists(pf)) roots.Add(pf);
        }
        string? best = null;
        DateTime bestTime = DateTime.MinValue;
        foreach (var root in roots)
        {
            foreach (var accountDir in Directory.EnumerateDirectories(root))
            {
                string candidate = Path.Combine(accountDir, "582010", "remote", "SAVEDATA1000");
                if (!File.Exists(candidate)) continue;
                var t = File.GetLastWriteTime(candidate);
                if (t > bestTime)
                {
                    bestTime = t;
                    best = candidate;
                }
            }
        }
        return best;
    }
}

