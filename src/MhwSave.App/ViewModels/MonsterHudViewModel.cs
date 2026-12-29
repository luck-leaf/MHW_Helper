using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MhwSave.Core.Hud;

namespace MhwSave.App.ViewModels;

/// <summary>属性弱点星级徽章（火水雷冰龙）。</summary>
public sealed class WeaknessChip
{
    private static readonly Brush Bg0 = Frozen("#1B2028");
    private static readonly Brush Bg1 = Frozen("#222B36");
    private static readonly Brush Bg2 = Frozen("#3A3020");
    private static readonly Brush Bg3 = Frozen("#43241F");
    private static readonly Brush Fg0 = Frozen("#5C6673");
    private static readonly Brush Fg1 = Frozen("#9FB0C2");
    private static readonly Brush Fg2 = Frozen("#F0C674");
    private static readonly Brush Fg3 = Frozen("#FF9E80");
    private static readonly Brush Bd0 = Frozen("#2A313B");
    private static readonly Brush Bd3 = Frozen("#8A4B3F");

    public string Element { get; init; } = "";
    public int Stars { get; init; }
    public string StarsText => Stars switch
    {
        >= 3 => "★★★",
        2 => "★★",
        1 => "★",
        _ => "—",
    };
    public Brush ChipBg => Stars switch { >= 3 => Bg3, 2 => Bg2, 1 => Bg1, _ => Bg0 };
    public Brush ChipFg => Stars switch { >= 3 => Fg3, 2 => Fg2, 1 => Fg1, _ => Fg0 };
    public Brush ChipBorder => Stars >= 3 ? Bd3 : Bd0;
    public string Tip => Stars <= 0 ? $"{Element}：无弱点" : $"{Element}：{Stars} 星弱点";

    private static Brush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}

/// <summary>任务目标下拉里的一只怪物。</summary>
public sealed class MonsterOption
{
    public MonsterHudInfo Info { get; init; } = null!;
    public string Name => Info.Name;
    public override string ToString() => Name;
}

/// <summary>锁定怪物卡片里的一行部位耐久 / 破坏计数。</summary>
public sealed class LivePartRow : INotifyPropertyChanged
{
    private static readonly Brush BarFill = Frozen("#5BB9A0");
    private static readonly Brush MechanicBrush = Frozen("#E8A33D");
    private static readonly Brush BuildupBrush = Frozen("#A78BFA");
    private static readonly Brush BreakNormal = Frozen("#B8C7DC");
    private static readonly Brush BreakDone = Frozen("#F2C94C");

    public event PropertyChangedEventHandler? PropertyChanged;

    public int Ordinal { get; }
    public MonsterPartInfo Def { get; }
    public string Name => Def.Name;

    private float _hp;
    private float _maxHp;
    private int _broken;

    public LivePartRow(LiveMonsterPartSnapshot s)
    {
        Ordinal = s.Ordinal;
        Def = s.Def;
        Apply(s);
    }

    public double HpPercent => _maxHp > 0 ? Math.Clamp(_hp / _maxHp * 100.0, 0, 100) : 0;
    public string HpText => $"{_hp:0} / {_maxHp:0}";
    public Brush BarBrush => Def.Kind switch
    {
        MonsterPartKind.Mechanic => MechanicBrush,
        MonsterPartKind.Buildup => BuildupBrush,
        _ => BarFill,
    };
    public Brush BreakBrush => Def.Kind switch
    {
        MonsterPartKind.Mechanic => MechanicBrush,
        MonsterPartKind.Buildup => BuildupBrush,
        _ when Def.CanBreak && _broken >= Def.MaxBreakCount => BreakDone,
        _ => BreakNormal,
    };
    public string BreakText => Def.Kind switch
    {
        MonsterPartKind.Mechanic => "机制状态",
        MonsterPartKind.Buildup => "特殊积蓄",
        _ => Def.CanBreak ? $"破坏 {_broken}/{Def.MaxBreakCount}" : "不可破坏",
    };

    public void Apply(LiveMonsterPartSnapshot s)
    {
        bool hpChanged = Math.Abs(_hp - s.Hp) >= 0.5f || Math.Abs(_maxHp - s.MaxHp) >= 0.5f;
        bool brChanged = _broken != s.BrokenCount;
        _hp = s.Hp;
        _maxHp = s.MaxHp;
        _broken = s.BrokenCount;
        if (hpChanged)
        {
            Raise(nameof(HpPercent));
            Raise(nameof(HpText));
        }
        if (brChanged)
        {
            Raise(nameof(BreakText));
            Raise(nameof(BreakBrush));
        }
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private static Brush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}

/// <summary>队伍伤害列表里的一行队员。</summary>
public sealed class PartyMemberRow : INotifyPropertyChanged
{
    private static readonly Brush BarFill = Frozen("#E8A33D");

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name { get; }
    public bool IsLeader { get; }
    public Brush BarBrush => BarFill;
    private int _damage;
    private double _percent;

    public PartyMemberRow(LivePartyMemberSnapshot s)
    {
        Name = s.Name;
        IsLeader = s.IsLeader;
        Apply(s);
    }

    public int Damage => _damage;
    public double Percent => _percent;
    public double BarPercent => _percent;
    public string NameText => Name;
    public string DamageText => _damage.ToString("N0");
    public string PercentText => $"{_percent:0.0}%";

    public void Apply(LivePartyMemberSnapshot s)
    {
        bool changed = _damage != s.Damage || Math.Abs(_percent - s.Percent) >= 0.05;
        _damage = s.Damage;
        _percent = s.Percent;
        if (changed)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Damage)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DamageText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Percent)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PercentText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BarPercent)));
        }
    }

    private static Brush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}

/// <summary>地图内一只大怪的实时行（同一只怪的地址不变，只更新数值，避免整表重建闪烁）。</summary>
public sealed class LiveMonsterRow : INotifyPropertyChanged
{
    private static readonly Brush BarNormal = Frozen("#3A9E86");
    private static readonly Brush BarCapturable = Frozen("#E8A33D");
    private static readonly Brush CapNow = Frozen("#F2C94C");
    private static readonly Brush CapDim = Frozen("#7E8894");

    public event PropertyChangedEventHandler? PropertyChanged;

    public MonsterHudInfo Info { get; }
    public long Address { get; }
    public string Name => Info.Name;
    public BitmapSource? Icon { get; }
    public bool HasIcon => Icon != null;
    public IReadOnlyList<WeaknessChip> Weaknesses { get; }
    public bool CanCapture => Info.CanCapture;
    public bool HasCaptureLine => CanCapture;
    public double CapturePercent => Info.CapturePercent;
    /// <summary>只对当前锁定怪物展开部位详情。</summary>
    public ObservableCollection<LivePartRow> Parts { get; } = new();
    public bool ShowParts => IsTarget && Parts.Count > 0;

    private bool _compactParts;
    private LiveMonsterSnapshot? _lastSnapshot;
    /// <summary>精简模式：普通部位仅在剩余血量低于 50% 时显示，隐藏项不占用布局。</summary>
    public bool CompactParts
    {
        get => _compactParts;
        set
        {
            if (_compactParts == value) return;
            _compactParts = value;
            if (_lastSnapshot != null) ApplyParts(_lastSnapshot);
        }
    }

    private double _hpPercent;
    private float _hp;
    private float _maxHp;
    private bool _isTarget;
    private bool _isCapturableNow;

    public LiveMonsterRow(LiveMonsterSnapshot s)
    {
        Info = s.Info;
        Address = s.Address;
        Icon = IconProvider.GetMonsterIcon(s.Info.Em);
        Weaknesses = HudWeakness.Build(s.Info);
        Apply(s);
    }

    public double HpPercent
    {
        get => _hpPercent;
        private set
        {
            if (Math.Abs(_hpPercent - value) < 0.001) return;
            _hpPercent = value;
            Raise(nameof(HpPercent));
            Raise(nameof(PercentText));
        }
    }

    public float Hp
    {
        get => _hp;
        private set
        {
            if (Math.Abs(_hp - value) < 0.5f) return;
            _hp = value;
            Raise(nameof(HpText));
        }
    }

    public float MaxHp
    {
        get => _maxHp;
        private set
        {
            if (Math.Abs(_maxHp - value) < 0.5f) return;
            _maxHp = value;
            Raise(nameof(HpText));
        }
    }

    public bool IsTarget
    {
        get => _isTarget;
        private set
        {
            if (_isTarget == value) return;
            _isTarget = value;
            Raise(nameof(IsTarget));
            Raise(nameof(ShowParts));
        }
    }

    public bool IsCapturableNow
    {
        get => _isCapturableNow;
        private set
        {
            if (_isCapturableNow == value) return;
            _isCapturableNow = value;
            Raise(nameof(IsCapturableNow));
            Raise(nameof(BarBrush));
            Raise(nameof(CaptureBrush));
            Raise(nameof(CaptureText));
        }
    }

    public string HpText => $"{_hp:0} / {_maxHp:0}";
    public string PercentText => $"{_hpPercent:0.0}%";
    public Brush BarBrush => IsCapturableNow ? BarCapturable : BarNormal;
    public Brush CaptureBrush => IsCapturableNow ? CapNow : CapDim;

    public string CaptureText
    {
        get
        {
            if (!CanCapture) return "不可捕捉（古龙等）";
            return IsCapturableNow
                ? $"● 可捕捉 · 血量已低于 {CapturePercent:0}%"
                : $"可捕捉线 {CapturePercent:0}%";
        }
    }

    public void Apply(LiveMonsterSnapshot s)
    {
        _lastSnapshot = s;
        MaxHp = s.MaxHp;
        HpPercent = s.HpPercent;
        Hp = s.Hp;
        IsTarget = s.IsTarget;
        IsCapturableNow = s.IsCapturableNow;
        ApplyParts(s);
    }

    private void ApplyParts(LiveMonsterSnapshot s)
    {
        if (!s.IsTarget)
        {
            if (Parts.Count > 0)
            {
                Parts.Clear();
                Raise(nameof(ShowParts));
            }
            return;
        }

        var snaps = s.Parts
            .Where(p => !_compactParts || p.Def.Kind != MonsterPartKind.Part || p.HpPercent < 50.0)
            .OrderBy(p => (int)p.Def.Kind)
            .ThenBy(p => p.Ordinal)
            .ToList();
        bool rebuild = Parts.Count != snaps.Count;
        if (!rebuild)
        {
            for (int i = 0; i < snaps.Count; i++)
            {
                if (Parts[i].Ordinal != snaps[i].Ordinal || !ReferenceEquals(Parts[i].Def, snaps[i].Def))
                {
                    rebuild = true;
                    break;
                }
            }
        }

        if (rebuild)
        {
            Parts.Clear();
            foreach (var p in snaps) Parts.Add(new LivePartRow(p));
            Raise(nameof(ShowParts));
        }
        else
        {
            for (int i = 0; i < snaps.Count; i++) Parts[i].Apply(snaps[i]);
        }
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private static Brush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}

internal static class HudWeakness
{
    private static readonly (string Key, string Cn)[] Elements =
    {
        ("fire", "火"), ("water", "水"), ("thunder", "雷"), ("ice", "冰"), ("dragon", "龙"),
    };

    public static IReadOnlyList<WeaknessChip> Build(MonsterHudInfo info) =>
        Elements.Select(e => new WeaknessChip
        {
            Element = e.Cn,
            Stars = info.Star(e.Key),
        }).ToList();
}

/// <summary>
/// 怪物 HUD 页：定时只读轮询游戏进程的内存，显示地图内大型怪物实时血量 / 可捕捉线 / 弱点属性，
/// 并提供「接取任务 · 目标弱点」查询区（选一只怪看五属性弱点星级与可捕捉阈值）。
/// </summary>
public sealed class MonsterHudViewModel : INotifyPropertyChanged
{
    private static readonly Brush DotOn = Frozen("#3FB984");
    private static readonly Brush DotWarn = Frozen("#E8A33D");
    private static readonly Brush DotOff = Frozen("#6F7A88");

    public event PropertyChangedEventHandler? PropertyChanged;

    private readonly MhwGameReader _reader = new();
    private DispatcherTimer? _timer;
    private bool _pageActive;
    private bool _overlayOpen;
    private bool _firstPoll = true;

    /// <summary>悬浮窗开关请求（MainWindow 负责创建 / 关闭 HudOverlayWindow）。</summary>
    public event Action<bool>? OverlayRequested;

    public bool IsOverlayOpen => _overlayOpen;
    public string OverlayButtonText => _overlayOpen ? "关闭悬浮窗" : "悬浮到游戏窗口";

    private bool _overlayEditing;
    /// <summary>悬浮窗是否处于「调整位置 / 大小」状态（由 MainWindow 根据悬浮窗切换结果回写）。</summary>
    public bool IsOverlayEditing
    {
        get => _overlayEditing;
        set
        {
            if (_overlayEditing == value) return;
            _overlayEditing = value;
            Raise(nameof(OverlayEditButtonText));
        }
    }
    public string OverlayEditButtonText => _overlayEditing ? "完成调整" : "调整位置 / 大小";

    public void ToggleOverlay() => SetOverlayOpen(!_overlayOpen);

    /// <summary>启动时按上次保存的开关状态恢复悬浮窗显示。</summary>
    public void RestoreOverlayOpenState()
    {
        if (AppSettingsStore.HudOverlayOpen && !_overlayOpen) SetOverlayOpen(true);
    }

    public void SetOverlayOpen(bool open)
    {
        if (_overlayOpen == open) return;
        _overlayOpen = open;
        AppSettingsStore.HudOverlayOpen = open;
        if (!open) IsOverlayEditing = false;
        Raise(nameof(IsOverlayOpen));
        Raise(nameof(OverlayButtonText));
        OverlayRequested?.Invoke(open);
        if (open)
        {
            _firstPoll = true;
            StartTimer();
        }
        else if (!_pageActive)
        {
            StopAndReset();
        }
    }

    public ObservableCollection<LiveMonsterRow> Monsters { get; } = new();
    public ObservableCollection<MonsterOption> MonsterOptions { get; } = new();
    public ObservableCollection<PartyMemberRow> PartyMembers { get; } = new();

    // ───────── HUD 显示项（持久化到 settings.json） ─────────
    private bool _showPartInfo = AppSettingsStore.HudShowParts;
    public bool ShowPartInfo
    {
        get => _showPartInfo;
        set
        {
            if (_showPartInfo == value) return;
            _showPartInfo = value;
            AppSettingsStore.HudShowParts = value;
            Raise(nameof(ShowPartInfo));
            OnDisplayOptionsChanged();
        }
    }

    private bool _compactPartInfo = AppSettingsStore.HudCompactParts;
    /// <summary>部位精简模式：仅显示剩余血量低于 50% 的普通部位；高于等于 50% 的部位不占布局。</summary>
    public bool CompactPartInfo
    {
        get => _compactPartInfo;
        set
        {
            if (_compactPartInfo == value) return;
            _compactPartInfo = value;
            AppSettingsStore.HudCompactParts = value;
            Raise(nameof(CompactPartInfo));
            foreach (var row in Monsters) row.CompactParts = value;
            OnDisplayOptionsChanged();
        }
    }

    private bool _showMechanicState = AppSettingsStore.HudShowMechanics;
    public bool ShowMechanicState
    {
        get => _showMechanicState;
        set
        {
            if (_showMechanicState == value) return;
            _showMechanicState = value;
            AppSettingsStore.HudShowMechanics = value;
            Raise(nameof(ShowMechanicState));
            OnDisplayOptionsChanged();
        }
    }

    private bool _showBuildupState = AppSettingsStore.HudShowBuildups;
    public bool ShowBuildupState
    {
        get => _showBuildupState;
        set
        {
            if (_showBuildupState == value) return;
            _showBuildupState = value;
            AppSettingsStore.HudShowBuildups = value;
            Raise(nameof(ShowBuildupState));
            OnDisplayOptionsChanged();
        }
    }

    private bool _showTeamDamage = AppSettingsStore.HudShowTeamDamage;
    public bool ShowTeamDamage
    {
        get => _showTeamDamage;
        set
        {
            if (_showTeamDamage == value) return;
            _showTeamDamage = value;
            AppSettingsStore.HudShowTeamDamage = value;
            Raise(nameof(ShowTeamDamage));
            Raise(nameof(ShowPartySection));
            Raise(nameof(ShowPartyEmptyHint));
            OnDisplayOptionsChanged();
        }
    }

    public bool ShowPartySection => ShowTeamDamage && PartyMembers.Count > 0;
    public bool ShowPartyEmptyHint => ShowTeamDamage && PartyMembers.Count == 0;
    /// <summary>有怪物但还没锁定目标时，提示用户部位/机制/积蓄只对锁定怪物展开。</summary>
    public bool ShowNoTargetHint => HasMonsters && !Monsters.Any(m => m.IsTarget)
        && (ShowPartInfo || ShowMechanicState || ShowBuildupState);

    private string _partyTotalText = "";
    public string PartyTotalText { get => _partyTotalText; private set { if (_partyTotalText == value) return; _partyTotalText = value; Raise(); } }

    private void OnDisplayOptionsChanged()
    {
        if (!ShowTeamDamage) ClearParty();
        Raise(nameof(ShowNoTargetHint));
        if (_demoMode) return;
        if (_pageActive || _overlayOpen)
        {
            _firstPoll = true;
            OnTick(this, EventArgs.Empty);
        }
    }

    public MonsterHudViewModel()
    {
        foreach (var m in MonsterHudCatalog.All.OrderBy(x => x.GameId == 0 ? 1 : 0).ThenBy(x => x.Name, StringComparer.Ordinal))
            MonsterOptions.Add(new MonsterOption { Info = m });

        // 默认选中「火龙」，没有就取第一只
        SelectedMonster = MonsterOptions.FirstOrDefault(o => o.Name == "火龙") ?? MonsterOptions.FirstOrDefault();
    }

    // ───────── 状态条 ─────────
    private string _statusText = "未检测到游戏";
    public string StatusText { get => _statusText; private set { if (_statusText == value) return; _statusText = value; Raise(); } }

    private string _statusDetail = "";
    public string StatusDetail { get => _statusDetail; private set { if (_statusDetail == value) return; _statusDetail = value; Raise(); } }

    private Brush _statusBrush = DotOff;
    public Brush StatusBrush { get => _statusBrush; private set { if (ReferenceEquals(_statusBrush, value)) return; _statusBrush = value; Raise(); } }

    public string PollHint => "每 0.3 秒只读刷新";

    private string _emptyText = "正在读取游戏进程…";
    public string EmptyText { get => _emptyText; private set { if (_emptyText == value) return; _emptyText = value; Raise(); } }

    public bool HasMonsters => Monsters.Count > 0;
    public bool ShowEmptyState => Monsters.Count == 0;
    public bool ShowCaptureLegend => HasMonsters;

    // ───────── 接取任务 · 目标弱点 ─────────
    private MonsterOption? _selectedMonster;
    public MonsterOption? SelectedMonster
    {
        get => _selectedMonster;
        set
        {
            if (ReferenceEquals(_selectedMonster, value)) return;
            _selectedMonster = value;
            Raise();
            RefreshTarget();
        }
    }

    private string _targetName = "—";
    public string TargetName { get => _targetName; private set { if (_targetName == value) return; _targetName = value; Raise(); } }

    private string _targetCaptureText = "";
    public string TargetCaptureText { get => _targetCaptureText; private set { if (_targetCaptureText == value) return; _targetCaptureText = value; Raise(); } }

    private BitmapSource? _targetIcon;
    public BitmapSource? TargetIcon { get => _targetIcon; private set { if (ReferenceEquals(_targetIcon, value)) return; _targetIcon = value; Raise(); Raise(nameof(TargetHasIcon)); } }
    public bool TargetHasIcon => TargetIcon != null;

    private IReadOnlyList<WeaknessChip> _targetWeaknesses = new List<WeaknessChip>();
    public IReadOnlyList<WeaknessChip> TargetWeaknesses { get => _targetWeaknesses; private set { _targetWeaknesses = value; Raise(); } }

    private void RefreshTarget()
    {
        var info = SelectedMonster?.Info;
        if (info == null)
        {
            TargetName = "—";
            TargetCaptureText = "";
            TargetIcon = null;
            TargetWeaknesses = new List<WeaknessChip>();
            return;
        }

        TargetName = info.Name;
        TargetIcon = IconProvider.GetMonsterIcon(info.Em);
        TargetCaptureText = info.CanCapture
            ? $"可捕捉：血量 ≤ {info.CapturePercent:0}% 时可捕获"
            : "不可捕捉（古龙等），只能讨伐";
        TargetWeaknesses = HudWeakness.Build(info);
    }

    // ───────── 启停 ─────────
    // 只要「HUD 页在前台」或「悬浮窗开着」任一成立就轮询；两者都不成立才停表清空
    public void SetActive(bool active)
    {
        if (_pageActive == active) return;
        _pageActive = active;
        if (active)
        {
            _firstPoll = true;
            StartTimer();
        }
        else if (!_overlayOpen)
        {
            StopAndReset();
        }
    }

    private void StartTimer()
    {
        _timer ??= new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(300),
        };
        _timer.Tick -= OnTick;
        _timer.Tick += OnTick;
        if (!_timer.IsEnabled) _timer.Start();
        OnTick(this, EventArgs.Empty);
    }

    private void StopAndReset()
    {
        _timer?.Stop();
        if (_timer != null) _timer.Tick -= OnTick;
        ClearMonsters();
        ClearParty();
        StatusBrush = DotOff;
        StatusText = "未检测到游戏";
        StatusDetail = "";
        EmptyText = "进入本页后开始读取游戏进程";
    }

    public void Dispose()
    {
        _timer?.Stop();
        _timer = null;
        _pageActive = false;
        _overlayOpen = false;
        _reader.Dispose();
    }

    private bool _demoMode;

    /// <summary>截图/界面自检用（--huddemo）：不轮询游戏，塞几条假数据看血量条与可捕捉线的渲染。</summary>
    public void EnableDemo()
    {
        _demoMode = true;
        _timer?.Stop();
        Monsters.Clear();
        var specs = new (string Name, double HpPercent, bool IsTarget)[]
        {
            ("火龙", 68, true),
            ("蛮颚龙", 18, false),
            ("灭尽龙", 45, false),
        };
        long addr = 1;
        bool hasTarget = specs.Any(s => s.IsTarget);
        foreach (var sp in specs)
        {
            if (hasTarget && !sp.IsTarget) continue;
            var info = MonsterHudCatalog.ByName(sp.Name);
            if (info == null) continue;
            float max = 1000f;
            var demoParts = new List<LiveMonsterPartSnapshot>();
            if (sp.IsTarget)
            {
                int count = Math.Min(info.Parts.Count, 6);
                for (int i = 0; i < count; i++)
                {
                    var def = info.Parts[i];
                    float pmax = 800f + i * 150f;
                    double pct = i == 0 ? 0.35 : i == 1 ? 0.72 : i == 2 ? 0.15 : i == 3 ? 0.55 : 1.0;
                    int broken = 0;
                    if (def.CanBreak) broken = i == 0 ? Math.Min(1, def.MaxBreakCount) : i == 2 ? def.MaxBreakCount : 0;
                    demoParts.Add(new LiveMonsterPartSnapshot
                    {
                        Def = def,
                        Ordinal = i,
                        MaxHp = pmax,
                        Hp = (float)(pmax * pct),
                        BrokenCount = broken,
                    });
                }
            }
            var snap = new LiveMonsterSnapshot
            {
                Info = info,
                Address = addr++,
                MaxHp = max,
                Hp = (float)(max * sp.HpPercent / 100.0),
                IsTarget = sp.IsTarget,
                Parts = demoParts,
            };
            Monsters.Add(new LiveMonsterRow(snap) { CompactParts = CompactPartInfo });
        }
        StatusBrush = DotOn;
        StatusText = "已连接游戏（演示数据）";
        StatusDetail = "数据表 421810 精确匹配";
        EmptyText = "";
        if (ShowTeamDamage)
        {
            ApplyParty(new[]
            {
                new LivePartyMemberSnapshot { Name = "幸运的叶子", Damage = 18420, Percent = 58.2, IsLeader = true },
                new LivePartyMemberSnapshot { Name = "Aibo", Damage = 9210, Percent = 29.1 },
                new LivePartyMemberSnapshot { Name = "猫车王", Damage = 4010, Percent = 12.7 },
            });
        }
        else
        {
            ClearParty();
        }
        Raise(nameof(HasMonsters));
        Raise(nameof(ShowEmptyState));
        Raise(nameof(ShowCaptureLegend));
        Raise(nameof(ShowNoTargetHint));
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!(_pageActive || _overlayOpen) || _demoMode) return;
        HudPollResult r;
        try
        {
            var options = new HudReadOptions
            {
                ReadParts = ShowPartInfo,
                ReadMechanics = ShowMechanicState,
                ReadBuildup = ShowBuildupState,
                ReadTeamDamage = ShowTeamDamage,
            };
            r = _reader.Poll(options);
        }
        catch (Exception ex)
        {
            StatusBrush = DotWarn;
            StatusText = "读取游戏内存失败";
            StatusDetail = ex.Message;
            EmptyText = "读取失败：" + ex.Message;
            return;
        }
        Apply(r);
    }

    private void Apply(HudPollResult r)
    {
        if (!r.GameRunning)
        {
            StatusBrush = DotOff;
            StatusText = "未检测到游戏";
            StatusDetail = "请先启动《怪物猎人：世界》";
        }
        else if (!r.Attached)
        {
            StatusBrush = DotWarn;
            StatusText = "已发现游戏进程，但未能读取内存";
            StatusDetail = r.Message;
        }
        else
        {
            StatusBrush = DotOn;
            StatusText = r.GameBuild > 0 ? $"已连接游戏（build {r.GameBuild}）" : "已连接游戏";
            StatusDetail = r.MapMatched
                ? $"数据表 {r.MapVersion} 精确匹配"
                : $"数据表 {r.MapVersion}（未找到该版本的表，用最新表近似）";
        }

        // 同步怪物列表：按地址复用行对象，位置按游戏内槽位顺序
        // 有锁定目标时只展示锁定目标，避免其他怪物挤占悬浮窗空间
        var targetSnaps = r.Monsters.Where(x => x.IsTarget).ToList();
        IReadOnlyList<LiveMonsterSnapshot> snaps = targetSnaps.Count > 0 ? targetSnaps : r.Monsters;
        var existing = Monsters.ToDictionary(x => x.Address);
        var keep = new HashSet<long>();

        for (int i = 0; i < snaps.Count; i++)
        {
            var s = snaps[i];
            keep.Add(s.Address);
            if (existing.TryGetValue(s.Address, out var row))
            {
                row.Apply(s);
                int cur = Monsters.IndexOf(row);
                if (cur != i && cur >= 0)
                {
                    if (i < Monsters.Count) Monsters.Move(cur, i);
                    else Monsters.Move(cur, Monsters.Count - 1);
                }
            }
            else
            {
                var nr = new LiveMonsterRow(s) { CompactParts = CompactPartInfo };
                if (i < Monsters.Count) Monsters.Insert(i, nr);
                else Monsters.Add(nr);
            }
        }

        for (int i = Monsters.Count - 1; i >= 0; i--)
            if (!keep.Contains(Monsters[i].Address)) Monsters.RemoveAt(i);

        if (!r.Attached)
            EmptyText = r.GameRunning
                ? "已发现游戏进程但无法读取内存\n请尝试以管理员身份运行本程序"
                : "未检测到《怪物猎人：世界》进程\n启动游戏并进入任务后，这里会实时显示大型怪物血量";
        else if (Monsters.Count == 0)
            EmptyText = _firstPoll || r.Monsters.Count == 0
                ? "已连接游戏，等待进入地图…\n进入任务后，这里会实时显示大型怪物血量与可捕捉线"
                : "";
        _firstPoll = false;

        if (HasMonsters) EmptyText = "";
        ApplyParty(r.Party);
        Raise(nameof(HasMonsters));
        Raise(nameof(ShowEmptyState));
        Raise(nameof(ShowCaptureLegend));
        Raise(nameof(ShowNoTargetHint));
    }

    private void ApplyParty(IReadOnlyList<LivePartyMemberSnapshot> snaps)
    {
        if (snaps.Count == 0)
        {
            ClearParty();
            return;
        }

        int total = snaps.Sum(x => x.Damage);
        PartyTotalText = total > 0 ? $"全队伤害 {total:N0}" : "等待任务伤害数据";

        bool rebuild = PartyMembers.Count != snaps.Count;
        if (!rebuild)
        {
            for (int i = 0; i < snaps.Count; i++)
            {
                if (PartyMembers[i].Name != snaps[i].Name || PartyMembers[i].IsLeader != snaps[i].IsLeader)
                {
                    rebuild = true;
                    break;
                }
            }
        }

        if (rebuild)
        {
            PartyMembers.Clear();
            foreach (var m in snaps) PartyMembers.Add(new PartyMemberRow(m));
        }
        else
        {
            for (int i = 0; i < snaps.Count; i++) PartyMembers[i].Apply(snaps[i]);
        }

        Raise(nameof(ShowPartySection));
        Raise(nameof(ShowPartyEmptyHint));
    }

    private void ClearParty()
    {
        if (PartyMembers.Count > 0) PartyMembers.Clear();
        PartyTotalText = "";
        Raise(nameof(ShowPartySection));
        Raise(nameof(ShowPartyEmptyHint));
    }

    private void ClearMonsters()
    {
        Monsters.Clear();
        Raise(nameof(HasMonsters));
        Raise(nameof(ShowEmptyState));
        Raise(nameof(ShowCaptureLegend));
        Raise(nameof(ShowNoTargetHint));
    }

    private void Raise(string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private static Brush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}