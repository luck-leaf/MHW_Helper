using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MhwSave.App.ViewModels;
using MhwSave.Core;
using MhwSave.Core.Costume;
using MhwSave.Core.Loadout;
using Microsoft.Win32;

namespace MhwSave.App;

public partial class MainWindow : Window
{
    private SaveViewModel _vm = null!;
    private string? _lastPath;
    private HudOverlayWindow? _hudOverlay;
    private bool _startupStarted;
    private bool _windowClosed;
    private readonly List<Action> _pendingAfterStartup = new();

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnWindowLoaded;
        Closed += OnWindowClosed;
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (_startupStarted) return;
        _startupStarted = true;
        await InitializeStartupAsync();
    }

    /// <summary>
    /// 窗口先显示 loading 遮罩，VM 构造（数据库/图标/配装模型）与存档解析都放到后台线程，
    /// 完成后再回到 UI 线程绑定 DataContext，避免启动时整段同步阻塞 UI。
    /// </summary>
    private async System.Threading.Tasks.Task InitializeStartupAsync()
    {
        string[] args = Environment.GetCommandLineArgs();
        // 忽略 --soft / --hard 之类开关，取第一个非开关参数作为存档路径
        string? argPath = args.Skip(1)
            .FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));

        SaveViewModel vm;
        string? path;
        try
        {
            StartupStatusText.Text = "正在加载装备库、图标与配置…";
            vm = await System.Threading.Tasks.Task.Run(() => new SaveViewModel());

            StartupStatusText.Text = "正在读取存档并整理库存…";
            path = await System.Threading.Tasks.Task.Run(() =>
            {
                string? p = !string.IsNullOrWhiteSpace(argPath)
                    ? argPath
                    : SaveViewModel.FindDefaultSave();
                if (!string.IsNullOrEmpty(p) && File.Exists(p))
                    vm.Load(p);
                else
                    vm.Load(""); // 触发一次失败提示，避免空表格
                return p;
            });
        }
        catch (Exception ex)
        {
            StartupStatusText.Text = "启动初始化失败：" + ex.Message;
            return;
        }

        if (_windowClosed)   // 加载期间用户已经关掉窗口：只清理后台建好的模型
        {
            vm.Hud.Dispose();
            vm.Costume.Dispose();
            return;
        }

        _vm = vm;
        _lastPath = !string.IsNullOrEmpty(path) && File.Exists(path) ? path : null;

        // 怪物 HUD 悬浮窗：开关由页面按钮 / 启动参数触发，窗口本体的位置跟随与鼠标穿透在 HudOverlayWindow 里
        _vm.Hud.OverlayRequested += OnHudOverlayRequested;

        // 详情面板：滑入动画 + 打开即回到顶部 + Esc 收起
        _vm.Detail.Opened += OnDetailOpened;
        _vm.Detail.ScrollTop = () => DetailScroll.ScrollToTop();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && _vm.Detail.IsOpen)
            {
                _vm.Detail.Close();
                e.Handled = true;
            }
        };

        DataContext = _vm;

        StartupStatusText.Text = "正在准备界面…";
        ConfigureStartup();
        MainShell.Visibility = Visibility.Visible;

        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        StartupOverlay.Visibility = Visibility.Collapsed;

        foreach (var act in _pendingAfterStartup)
            _ = Dispatcher.BeginInvoke(act, System.Windows.Threading.DispatcherPriority.Background);
        _pendingAfterStartup.Clear();

        _vm.Hud.RestoreOverlayOpenState();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _windowClosed = true;
        _hudOverlay?.Close();
        _hudOverlay = null;
        if (_vm is null) return;
        _vm.Hud.Dispose();
        _vm.Costume.Dispose();
    }

    /// <summary>登记启动初始化完成、窗口可见之后再执行的参数动作（替代原先的 Loaded +=）。</summary>
    private void RunAfterStartup(Action action) => _pendingAfterStartup.Add(action);

    private void ConfigureStartup()
    {
        // --page=deco 之类：启动即切到指定页（便于截图/直达）
        var pageArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase));
        var tabArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--dbtab=", StringComparison.OrdinalIgnoreCase));
        if (tabArg != null && int.TryParse(tabArg["--dbtab=".Length..], out int dbTab))
            _vm.DbTabIndex = dbTab;

        // --decoq=攻击：启动即带库存搜索词（便于直达/截图验证）
        var decoQArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--decoq=", StringComparison.OrdinalIgnoreCase));
        if (decoQArg != null)
            _vm.DecoKeyword = decoQArg["--decoq=".Length..];

        // --decofilter="slot:4,count:2,skill:攻击"：启动即套上库存筛选（便于直达/截图验证）
        var decoFilterArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--decofilter=", StringComparison.OrdinalIgnoreCase));
        if (decoFilterArg != null)
            _vm.SetDecoFilterFromText(decoFilterArg["--decofilter=".Length..]);

        if (pageArg != null)
        {
            string key = pageArg["--page=".Length..];
            _vm.Navigate(key);
            for (int i = 0; i < _vm.Nav.Count; i++)
            {
                if (_vm.Nav[i].Key != key) continue;
                NavList.SelectedIndex = i;
                break;
            }
        }



        // --huddemo：怪物 HUD 页塞演示数据（截图/排版自检用，不读游戏内存）
        if (Environment.GetCommandLineArgs().Any(a => string.Equals(a, "--huddemo", StringComparison.OrdinalIgnoreCase)))
            _vm.Hud.EnableDemo();

        // --hudoverlay：启动即打开怪物血量悬浮窗（挂在游戏窗口左上角）
        if (Environment.GetCommandLineArgs().Any(a => string.Equals(a, "--hudoverlay", StringComparison.OrdinalIgnoreCase)))
            _vm.Hud.SetOverlayOpen(true);

        // --hudoverlayedit：启动即进入悬浮窗「调整位置 / 大小」状态（便于验证拖拽 / 截图）
        if (Environment.GetCommandLineArgs().Any(a => string.Equals(a, "--hudoverlayedit", StringComparison.OrdinalIgnoreCase)) && _hudOverlay != null)
        {
            _hudOverlay.SetEditing(true);
            _vm.Hud.IsOverlayEditing = true;
        }

        // --skillq="攻击"：把技能搜索框预填上（便于直达/截图）
        var skillQ = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--skillq=", StringComparison.OrdinalIgnoreCase));
        if (skillQ != null)
            _vm.Loadout.SkillQuery = skillQ["--skillq=".Length..];

        // --dbq="龙"：把数据库页搜索框预填上（便于直达/截图）
        var dbQArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--dbq=", StringComparison.OrdinalIgnoreCase));
        if (dbQArg != null)
            _vm.DbKeyword = dbQArg["--dbq=".Length..];

        // --dbrarity=10 / --dbtype=弓：预选数据库页的筛选（便于直达/截图）
        var dbRarityArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--dbrarity=", StringComparison.OrdinalIgnoreCase));
        if (dbRarityArg != null && int.TryParse(dbRarityArg["--dbrarity=".Length..], out int dbRarity))
        {
            var f = _vm.DbFilters.FirstOrDefault(x => x.Key == "rarity");
            var opt = f?.Options.FirstOrDefault(o => o.Value is int v && v == dbRarity);
            if (f != null && opt != null) f.Selected = opt;
        }

        var dbTypeArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--dbtype=", StringComparison.OrdinalIgnoreCase));
        if (dbTypeArg != null)
        {
            string want = dbTypeArg["--dbtype=".Length..];
            var f = _vm.DbFilters.FirstOrDefault(x => x.Key == "type");
            var opt = f?.Options.FirstOrDefault(o => o.Value is string s && s == want);
            if (f != null && opt != null) f.Selected = opt;
        }

        // --dbfilter="element:火,def:gte800,skills:2"：一次预选多个筛选维度（便于直达/截图）
        foreach (var spec in Environment.GetCommandLineArgs()
                     .Where(a => a.StartsWith("--dbfilter=", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var pair in spec["--dbfilter=".Length..]
                         .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int colon = pair.IndexOf(':');
                if (colon <= 0) continue;

                string key = pair[..colon].Trim();
                string want = pair[(colon + 1)..].Trim();

                var f = _vm.DbFilters.FirstOrDefault(x => x.Key == key);
                if (f == null) continue;

                var opt = f.Options.FirstOrDefault(o => o.Value switch
                {
                    int iv => int.TryParse(want, out int wv) && iv == wv,
                    string sv => string.Equals(sv, want, StringComparison.Ordinal),
                    _ => false,
                });
                if (opt != null) f.Selected = opt;
            }
        }

        // --dbsort=attack / 加上 --dbsortasc：按某一列排序（默认降序 = 从高到低）
        var dbSortArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--dbsort=", StringComparison.OrdinalIgnoreCase));
        if (dbSortArg != null)
        {
            bool asc = Environment.GetCommandLineArgs()
                .Any(a => a.Equals("--dbsortasc", StringComparison.OrdinalIgnoreCase));
            _vm.SetDbSort(dbSortArg["--dbsort=".Length..], !asc);
        }

        // --rarity=9 / --rarity=unlocked：可用装备口径（便于直达/截图）
        var rarityArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--rarity=", StringComparison.OrdinalIgnoreCase));
        if (rarityArg != null)
        {
            string rare = rarityArg["--rarity=".Length..].Trim();
            if (rare.Equals("unlocked", StringComparison.OrdinalIgnoreCase))
                _vm.Loadout.SelectedRarity = _vm.Loadout.RarityPicks[0];
            else if (int.TryParse(rare, out int rarityVal))
            {
                // 12 = 「不限」，不能落到第 0 项「仅已解锁」上
                var pick = _vm.Loadout.RarityPicks.FirstOrDefault(r => !r.UnlockedOnly && r.Value == rarityVal);
                if (pick != null) _vm.Loadout.SelectedRarity = pick;
            }
        }

        // --mode=deco：配装取向（gear 装备优先 / deco 珠子优先），便于直达/截图
        var modeArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--mode=", StringComparison.OrdinalIgnoreCase));
        if (modeArg != null)
        {
            bool deco = modeArg["--mode=".Length..].StartsWith("deco", StringComparison.OrdinalIgnoreCase);
            var mp = _vm.Loadout.ModePicks.FirstOrDefault(m => m.Value ==
                (deco ? LoadoutMode.DecoFirst : LoadoutMode.GearFirst));
            if (mp != null) _vm.Loadout.SelectedMode = mp;
        }

        // --exclude="回避性能,昏厥耐性"：排除词条，带这些技能的防具/珠子/护石都不选
        var exclArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--exclude=", StringComparison.OrdinalIgnoreCase));
        if (exclArg != null)
            _vm.Loadout.SetExcludesFromText(exclArg["--exclude=".Length..]);

        // --excludegear="精英·盛放头饰,体术护石3"：排除装备，排掉的防具/护石不进候选
        var exclGearArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--excludegear=", StringComparison.OrdinalIgnoreCase));
        if (exclGearArg != null)
            _vm.Loadout.SetEquipExcludesFromText(exclGearArg["--excludegear=".Length..]);

        // --weapon="黑龙弓"：启动即按名字选中武器（三级下拉同步摆好，便于直达/截图）
        var weaponArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--weapon=", StringComparison.OrdinalIgnoreCase));
        if (weaponArg != null)
            _vm.Loadout.SelectWeapon(weaponArg["--weapon=".Length..]);

        // --charm="达人护石5"：启动即点名指定护石；--charm=auto 或不传 = 自动按目标择优
        var charmArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--charm=", StringComparison.OrdinalIgnoreCase));
        if (charmArg != null)
        {
            string cn = charmArg["--charm=".Length..].Trim();
            if (cn.Length > 0 && !cn.Equals("auto", StringComparison.OrdinalIgnoreCase))
                _vm.Loadout.PickCharm(new MhwSave.App.ViewModels.CharmPick { Name = cn });
        }

        // --goals="攻击:7,看破:7,弱点特效:3"：启动即预置配装目标并算一次（便于直达/截图）
        var goalsArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--goals=", StringComparison.OrdinalIgnoreCase));
        if (goalsArg != null)
        {
            _vm.Loadout.SetGoalsFromText(goalsArg["--goals=".Length..]);
            RunAfterStartup(() => _vm.Loadout.Solve());
        }

        // --build="看破7"：启动即调出某套已存方案（按名字包含匹配，便于直达/截图）
        var buildArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--build=", StringComparison.OrdinalIgnoreCase));
        if (buildArg != null)
        {
            string key = buildArg["--build=".Length..].Trim();
            RunAfterStartup(() => _ = SelectBuildAfterDelayAsync(key));
        }

        // --detail="item:燕雀石" / "weapon:巨剑3"：启动即打开某条详情（便于直达/截图）
        var detailArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--detail=", StringComparison.OrdinalIgnoreCase));
        if (detailArg != null)
        {
            string spec = detailArg["--detail=".Length..];
            int colon = spec.IndexOf(':');
            if (colon > 0)
            {
                string kind = spec[..colon].Trim();
                string key = spec[(colon + 1)..].Trim();
                RunAfterStartup(() => _vm.Detail.Open(kind, key));
            }
        }

        // --configlib：启动即打开配装配置库（便于直达/截图）
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--configlib", StringComparison.OrdinalIgnoreCase)))
            RunAfterStartup(() => _vm.Loadout.OpenConfigLibrary());

        // --savedlg：启动即打开「保存配置」弹窗（便于直达/截图）
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--savedlg", StringComparison.OrdinalIgnoreCase)))
            RunAfterStartup(() => _vm.Loadout.OpenSaveDialog());

        // --buildlib：启动即打开「已存方案」弹窗（便于直达/截图）
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--buildlib", StringComparison.OrdinalIgnoreCase)))
            RunAfterStartup(() => _vm.Loadout.OpenBuildsLibrary());

        // --help：启动即展开配装页说明弹窗（便于直达/截图）
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--help", StringComparison.OrdinalIgnoreCase)))
            RunAfterStartup(() => HelpToggle.IsChecked = true);

        // --unlock-check：把「仅已解锁」的判定过程写到 _unlock.txt（诊断用）
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--unlock-check", StringComparison.OrdinalIgnoreCase)))
            RunAfterStartup(() =>
            {
                try
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(AppContext.BaseDirectory, "_unlock.txt"),
                        _vm.Loadout.DiagnoseUnlocked(), System.Text.Encoding.UTF8);
                }
                catch { /* 诊断失败不影响主流程 */ }
                Application.Current.Shutdown();
            });

        // --scrollend：蓄到左下角（护石卡）便于直达/截图
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--scrollend", StringComparison.OrdinalIgnoreCase)))
            RunAfterStartup(() => Dispatcher.BeginInvoke(new Action(() => LeftPaneScroll.ScrollToEnd()),
                System.Windows.Threading.DispatcherPriority.Background));

        // --diag：等布局稳定后统计「实际生成的行容器数」与上次刷新耗时，写到程序目录 _diag.txt
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--diag", StringComparison.OrdinalIgnoreCase)))
            RunAfterStartup(() => _ = WriteDiagnostics());

        // --store-test：走一遍「存预设 → 存方案 → 调出方案」的真实链路并写盘，
        // 结果落到 _store.txt（用来验证落盘与还原，跑完自己删掉测试条目）
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--store-test", StringComparison.OrdinalIgnoreCase)))
            RunAfterStartup(() => _ = StoreTest());
    }

    private async System.Threading.Tasks.Task SelectBuildAfterDelayAsync(string key)
    {
        // 等 --goals 触发的求解先落完，否则异步结果会把调出的方案顶掉（仅诊断参数场景）
        await System.Threading.Tasks.Task.Delay(1200);
        var hit = _vm.Loadout.Builds.FirstOrDefault(b => b.Name.Contains(key, StringComparison.OrdinalIgnoreCase));
        if (hit != null) _vm.Loadout.SelectedBuild = hit;
    }

    private async System.Threading.Tasks.Task StoreTest()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "_store.txt");
        void Emit(string line)
        {
            try { File.AppendAllText(path, line + Environment.NewLine); } catch { }
        }
        try { File.Delete(path); } catch { }

        await System.Threading.Tasks.Task.Delay(1200);

        var lo = _vm.Loadout;
        Emit($"file={MhwSave.App.ViewModels.LoadoutStore.FilePath}");
        Emit($"初始 presets={lo.Presets.Count} builds={lo.Builds.Count}");
        // 先清空旧配置，保证本轮从「一条都没存过」开始
        if (lo.Presets.Count > 0)
        {
            lo.OpenConfigLibrary();
            foreach (var row in lo.ConfigSlots.ToList()) lo.DeleteConfigSlot(row);
            lo.CloseConfigLibrary();
        }
        lo.SetGoalsFromText("攻击:4:必须,看破:3:尽量");

        // 1) 第一次点「保存当前配置」：不弹窗，直接存成「配置1」
        lo.SavePresetNow();
        Emit($"首次保存 弹窗={lo.IsConfigDialogOpen} 保存模式={lo.IsSaveMode} presets={lo.Presets.Count} 名={lo.Presets.FirstOrDefault()?.Name} 选中={lo.SelectedPreset?.Name} 状态={lo.SummaryText}");

        // 2) 改目标后再点保存：弹保存配置窗，列出已有「配置1」可覆盖
        lo.SetGoalsFromText("挑战者:5:必须,攻击:4:尽量");
        lo.SavePresetNow();
        Emit($"再点保存 弹窗={lo.IsConfigDialogOpen} 保存模式={lo.IsSaveMode} 标题={lo.ConfigDialogTitle} 条目={lo.ConfigSlots.Count} 行可覆盖={lo.ConfigSlots.FirstOrDefault()?.AllowOverwrite} 行可管理={lo.ConfigSlots.FirstOrDefault()?.AllowManage} 另存文案={lo.SaveAsNewLabel}");

        // 3) 选「覆盖配置1」：只换内容，名字不变
        var row1 = lo.ConfigSlots.First(r => r.Name == "配置1");
        lo.OverwriteConfigSlot(row1);
        var p1 = lo.Presets.First(p => p.Name == "配置1");
        Emit($"覆盖后 弹窗={lo.IsConfigDialogOpen} 保存模式={lo.IsSaveMode} presets={lo.Presets.Count} 名={p1.Name} 目标=\"{string.Join(",", p1.Goals.Select(g => g.Skill + g.Level + g.Tier))}\" 状态={lo.SummaryText}");

        // 4) 再点保存 → 另存为新配置：默认名「配置2」，不弹命名框
        lo.SetGoalsFromText("体术:3:必须,攻击:2:尽量");
        lo.SavePresetNow();
        Emit($"另存前 弹窗={lo.IsConfigDialogOpen} 另存文案={lo.SaveAsNewLabel}");
        lo.SaveAsNewPreset();
        Emit($"另存后 presets={lo.Presets.Count} 名={string.Join("/", lo.Presets.Select(p => p.Name))} 选中={lo.SelectedPreset?.Name} 状态={lo.SummaryText}");

        // 5) 配置库：载入「配置1」会换条件并关窗
        lo.OpenConfigLibrary();
        Emit($"配置库 模式={lo.IsSaveMode} 标题={lo.ConfigDialogTitle} 条目={lo.ConfigSlots.Count} 可载入={lo.ConfigSlots.FirstOrDefault()?.AllowLoad}");
        var row1b = lo.ConfigSlots.First(r => r.Name == "配置1");
        lo.LoadConfigSlot(row1b);
        Emit($"载入后 当前={lo.SelectedPreset?.Name} 目标=\"{string.Join(",", lo.Goals.Select(g => g.Name + g.Level + g.TierText))}\" 弹窗关={!lo.IsConfigDialogOpen}");

        // 6) 删掉「配置2」后再另存：默认名回填「配置2」
        lo.OpenConfigLibrary();
        lo.DeleteConfigSlot(lo.ConfigSlots.First(r => r.Name == "配置2"));
        lo.CloseConfigLibrary();
        lo.SetGoalsFromText("看破:7:必须");
        lo.SavePresetNow();
        Emit($"删后另存文案={lo.SaveAsNewLabel}");
        lo.SaveAsNewPreset();
        Emit($"删后另存 presets={lo.Presets.Count} 名={string.Join("/", lo.Presets.Select(p => p.Name))} 状态={lo.SummaryText}");

        // 7) 条目上「改名」：改的是这一行，不一定是当前
        lo.OpenConfigLibrary();
        var rowC = lo.ConfigSlots.First(r => r.Name == "配置2");
        lo.BeginRenameSlot(rowC);
        Emit($"改名条 标题={lo.PresetNamingTitle} 预填={lo.PresetNameInput}");
        lo.PresetNameInput = "C改名";
        lo.ConfirmSavePreset();
        Emit($"改名后 C名={lo.Presets.FirstOrDefault(p => p.Name.StartsWith("C"))?.Name} 当前仍是={lo.SelectedPreset?.Name}");

        // 条目上「删除」：删的不是当前，当前不受影响
        var rowC2 = lo.ConfigSlots.First(r => r.Name == "C改名");
        lo.DeleteConfigSlot(rowC2);
        Emit($"删条目后 presets={lo.Presets.Count} 当前={lo.SelectedPreset?.Name} 条目={lo.ConfigSlots.Count} 状态={lo.SummaryText}");
        lo.CloseConfigLibrary();

        // 8) 方案：存 → 下拉选中即调出
        var card = lo.Results.FirstOrDefault();
        Emit($"结果卡={(card == null ? "无" : card.BadgeText + " / 件 " + card.Pieces.Count)}");
        lo.SaveBuild(card);
        Emit($"存方案 builds={lo.Builds.Count} 选中={lo.SelectedBuild?.Name} 副标题={lo.SelectedBuildSubText}");

        var reload = MhwSave.App.ViewModels.LoadoutStore.Load();
        Emit($"回读 presets={reload.Presets.Count} builds={reload.Builds.Count} 首个配置={reload.Presets.FirstOrDefault()?.Name} 目标数={reload.Presets.FirstOrDefault()?.Goals.Count}");
        var rb = reload.Builds.FirstOrDefault();
        if (rb != null)
            Emit($"回读方案 件={rb.Pieces.Count} 珠={rb.Decos.Count} 加分={rb.ExtraPills.Count} 护石={rb.Charm}");

        lo.SelectedBuild = null;                       // 先清掉选中，模拟用户重新点下拉
        lo.SelectedBuild = lo.Builds.FirstOrDefault();
        Emit($"选中即调出 卡数={lo.Results.Count} 徽章={lo.Results.FirstOrDefault()?.BadgeText}");

        // 9) 删光配置 / 删当前方案，看空态
        foreach (var row in lo.ConfigSlots.ToList()) lo.DeleteConfigSlot(row);
        Emit($"清空配置 presets={lo.Presets.Count} 空态={lo.HasConfigSlots} 计数文案={lo.ConfigSlotCountText} 当前名={lo.CurrentPresetName}");
        lo.DeleteSelectedBuild();
        Emit($"删方案后 builds={lo.Builds.Count} 选中={(lo.SelectedBuild == null ? "null" : lo.SelectedBuild.Name)}");
        Emit("done");
    }

    private async System.Threading.Tasks.Task WriteDiagnostics()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "_diag.txt");
        void Emit(string line)
        {
            try { File.AppendAllText(path, line + Environment.NewLine); } catch { }
        }

        try { File.Delete(path); } catch { }

        await System.Threading.Tasks.Task.Delay(1500);
        _vm.Navigate("db");
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);

        Emit($"containers={CountItemContainers(this)}");
        Emit($"refresh={_vm.LastRefreshInfo}");

        // 真实链路：改 Tab → 等渲染优先级跑完（含布局 + 绘制），这才是肉眼感知的那一下
        for (int tab = 0; tab < 10; tab++)
        {
            var sw = Stopwatch.StartNew();
            _vm.DbTabIndex = tab;
            double setMs = sw.Elapsed.TotalMilliseconds;
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);
            sw.Stop();
            var liveBox = FindAll<ListBox>(this).FirstOrDefault(lb => lb.IsVisible && lb.Items.Count > 20);
            var boxInfo = liveBox is null ? "" : $" · lb {liveBox.Items.Count} 行/容器 {CountItemContainers(liveBox)}";
            Emit($"tab{tab} 设置 {setMs,6:F1} ms / 渲染 {sw.Elapsed.TotalMilliseconds - setMs,6:F1} ms · {_vm.LastRefreshInfo}{boxInfo}");
        }

        // 再来一轮：容器都建过了，衡量「再次切同一个 Tab」还要付多少
        foreach (int tab in new[] { 1, 2, 5, 1, 2, 5 })
        {
            var sw = Stopwatch.StartNew();
            _vm.DbTabIndex = tab;
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);
            Emit($"revisit tab{tab} {sw.Elapsed.TotalMilliseconds,7:F1} ms");
        }

        // 搜索一次（输入关键字 + 清空）在已初始化页签上的耗时
        for (int tab = 0; tab <= 8; tab++)
        {
            _vm.DbTabIndex = tab;
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);
            var sw = Stopwatch.StartNew();
            _vm.DbKeyword = "龙";
            double setMs = sw.Elapsed.TotalMilliseconds;
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);
            double hitMs = sw.Elapsed.TotalMilliseconds - setMs;
            sw.Restart();
            _vm.DbKeyword = "";
            double clearSetMs = sw.Elapsed.TotalMilliseconds;
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);
            Emit($"search tab{tab} 输入 设置 {setMs,5:F1}+渲染 {hitMs,5:F1} ms / 清空 设置 {clearSetMs,5:F1}+渲染 {sw.Elapsed.TotalMilliseconds - clearSetMs,5:F1} ms");
        }

        // 只重建筛选条（不动 Tab、不动集合）：看 ComboBox 重建占多少
        for (int i = 0; i < 3; i++)
        {
            var sw = Stopwatch.StartNew();
            _vm.RebuildDbFilters();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);
            Emit($"filters-only {sw.Elapsed.TotalMilliseconds,7:F1} ms");
        }

        // 只对当前可见 ListView（素材表）发一次同内容 Reset：看容器重建占多少
        for (int i = 0; i < 3; i++)
        {
            var sw = Stopwatch.StartNew();
            var snap = _vm.DbItems.ToList();
            _vm.DbItems.ReplaceAll(snap);
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);
            Emit($"reset-only({snap.Count} 行) {sw.Elapsed.TotalMilliseconds,7:F1} ms");
        }

        // 滚动基准：当前 Tab 连续滚 40 格 × 60px
        if (FindAll<ListView>(this).FirstOrDefault(lv => lv.IsVisible) is { } live
            && FindScrollViewer(live) is { } scroll)
        {
            var sw = Stopwatch.StartNew();
            double worst = 0;
            int steps = 0;
            for (int i = 0; i < 40; i++)
            {
                var one = Stopwatch.StartNew();
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset + 60);
                UpdateLayout();
                one.Stop();
                worst = Math.Max(worst, one.Elapsed.TotalMilliseconds);
                steps++;
            }
            sw.Stop();
            Emit($"scroll {steps} 格 共 {sw.Elapsed.TotalMilliseconds,7:F1} ms · 平均 {sw.Elapsed.TotalMilliseconds / Math.Max(1, steps),5:F1} ms · 最差 {worst,5:F1} ms · 位置 {scroll.VerticalOffset:F0}/{scroll.ScrollableHeight:F0}");
        }

        Emit("");
        foreach (var lv in FindAll<ListView>(this))
            Emit($"listview items={lv.Items.Count} containers={CountItemContainers(lv)}");
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer sv) return sv;
        int kids = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < kids; i++)
            if (FindScrollViewer(VisualTreeHelper.GetChild(root, i)) is { } hit)
                return hit;
        return null;
    }

    private static int CountItemContainers(DependencyObject root)
    {
        int n = root is ListViewItem or ListBoxItem ? 1 : 0;
        int kids = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < kids; i++)
            n += CountItemContainers(VisualTreeHelper.GetChild(root, i));
        return n;
    }

    private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T hit) yield return hit;
        int kids = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < kids; i++)
            foreach (var x in FindAll<T>(VisualTreeHelper.GetChild(root, i)))
                yield return x;
    }

    // ═════════ 详情面板 ═════════

    /// <summary>面板打开时从右侧滑入（关闭交给绑定直接收起，不拖动画）。</summary>
    private void OnDetailOpened(bool open)
    {
        if (!open || DetailPanel is null) return;

        var slide = new TranslateTransform(26, 0);
        DetailPanel.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(26, 0, TimeSpan.FromMilliseconds(170))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
        DetailPanel.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(150)));
    }

    private void OnDetailClose(object sender, MouseButtonEventArgs e)
    {
        if (_litPieceRow is { } lit) lit.IsSelected = false;
        _litPieceRow = null;
        _vm.Detail.Close();
    }

    /// <summary>详情里的可点击行 → 跳到另一条详情（素材 ⇄ 装备 ⇄ 套装 ⇄ 怪物）。</summary>
    private void OnDetailLineClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is DetailLine line && line.IsLink)
        {
            if (_vm.Detail.Open(line.LinkKind, line.LinkKey)) e.Handled = true;
        }
    }

    /// <summary>数据库页表格行点击 → 按行对象类型打开对应详情。</summary>
    private void OnDbRowClick(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject)?.DataContext is not { } row) return;
        OpenDetail(row);
    }

    private void OpenDetail(object row)
    {
        var detail = _vm.Detail;
        switch (row)
        {
            case ItemDto item: detail.OpenItem(item); break;
            case WeaponDto w: detail.OpenWeapon(w); break;
            case ArmorPieceDto p: detail.OpenArmorPiece(p); break;
            case ArmorSetDto s: detail.OpenArmorSet(s); break;
            case CharmDto c: detail.OpenCharm(c); break;
            case DbDecoRow d when d.Info != null: detail.OpenDeco(d.Info); break;
            case SkillDto k: detail.OpenSkill(k); break;
            case MonsterDto m: detail.OpenMonster(m); break;
            case LocationDto l: detail.OpenLocation(l); break;
            case LayeredSetDto la: detail.OpenLayered(la); break;
        }
    }

    /// <summary>百科·武器派生树节点 → 打开这把武器的二级菜单（与表格行点击同一个面板）。</summary>
    private void OnWeaponTreeNodeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not string name) return;
        var typeCn = _vm.DbWeaponBoard.TypeCn;
        var w = MhwDatabase.Current.Weapons.FirstOrDefault(x => x.Name == name && x.TypeCn == typeCn)
                ?? MhwDatabase.Current.Weapons.FirstOrDefault(x => x.Name == name);
        if (w != null) _vm.Detail.OpenWeapon(w);
        e.Handled = true;
    }

    /// <summary>珠子库存页卡片区尺寸变化：按可用宽度重算每行张数与卡宽（虚拟化列表只重新分块）。</summary>
    private void OnDecoInventorySizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_vm is null) return;
        double avail = e.NewSize.Width - 18;   // 给纵向滚动条留位置
        if (avail < 220) return;
        _vm.ResizeDecoInventory(avail);
    }

    /// <summary>
    /// 百科珠子卡片区尺寸变化：先按最小卡宽算能放几列，再把这一行的宽度平均分给卡片，
    /// 窗口越大卡越大（图、字都跟着变大），不会只是一排小卡里多塞几张。
    /// </summary>
    private void OnDbDecoAreaSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_vm is null) return;   // 启动初始化完成前，控件先完成首次布局
        double avail = e.NewSize.Width - 20;   // 留出纵向滚动条和边距，不然最后一张正好被挤到下一行
        if (avail < 220) return;
        _vm.ResizeDbCards(4, avail);
    }

    /// <summary>百科·珠子卡片 → 打开这颗珠子的二级菜单（和珠子库存页点卡同一个面板）。</summary>
    private void OnDbDecoCardClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is DecoRow row)
        {
            var info = DecorationCatalog.LookupName(row.Name);
            if (info != null) _vm.Detail.OpenDeco(info);
            e.Handled = true;
        }
    }

    // ───────── 百科四张卡片区（护石 / 素材 / 词条 / 怪物）：尺寸变化重排 + 点卡开二级页面 ─────────

    /// <summary>
    /// 卡区宽度变化：先按最小卡宽定每行几张，再把这一行的宽度均分给卡片，
    /// 卡里的图与字跟着卡宽等比放大（窗口最大化时不会只是一排小卡堆在左边）。
    /// </summary>
    private void OnDbCardAreaSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_vm is null) return;
        if (sender is not FrameworkElement fe) return;
        int tab = (fe.Tag as string) switch
        {
            "charm" => 3,
            "item" => 5,
            "skill" => 6,
            "monster" => 7,
            _ => -1,
        };
        if (tab < 0) return;
        _vm.ResizeDbCards(tab, e.NewSize.Width - 20);
    }

    /// <summary>护石卡里的等级块：切到那一级（技能、稀有度、解锁条件一起换）。</summary>
    private void OnCharmLevelClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is DbCharmLevel chip
            && FindUpData<DbCharmCard>(fe) is { } card)
        {
            card.Select(chip.Level);
            e.Handled = true;
        }
    }

    private void OnDbCharmCardClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is DbCharmCard card && card.Current != null)
        {
            _vm.Detail.OpenCharm(card.Current);
            e.Handled = true;
        }
    }

    private void OnDbItemCardClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ItemDto item)
        {
            _vm.Detail.OpenItem(item);
            e.Handled = true;
        }
    }

    private void OnDbSkillCardClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is DbSkillCard card && card.Dto != null)
        {
            _vm.Detail.OpenSkill(card.Dto);
            e.Handled = true;
        }
    }

    private void OnDbMonsterCardClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is DbMonsterCard card && card.Dto != null)
        {
            _vm.Detail.OpenMonster(card.Dto);
            e.Handled = true;
        }
    }

    /// <summary>往上找第一个 DataContext 是指定类型的祖先（卡片里嵌套了列表时用）。</summary>
    private static T? FindUpData<T>(DependencyObject? d) where T : class
    {
        while (d != null)
        {
            if (d is FrameworkElement fe && fe.DataContext is T t) return t;
            d = VisualTreeHelper.GetParent(d);
        }
        return null;
    }

    // ───────── 武器派生树：滚轮横向、空白处拖拽平移、左栏固定跟随、按窗口宽度定档位 ─────────


    /// <summary>
    /// 普通滚轮纵向滚；纵向滚到头（树只有几十行）后继续滚就转成横向；
    /// 按住 Shift 直接横向滚。树比窗口宽时这一个键就能全看遍。
    /// </summary>
    private void OnWeaponTreeWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer sv) return;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (shift && sv.ScrollableWidth > 1)
        {
            sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta * 1.1);
            e.Handled = true;
            return;
        }
        if (sv.ScrollableHeight <= 1 && sv.ScrollableWidth > 1)
        {
            sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta * 1.1);
            e.Handled = true;
        }
    }

    /// <summary>右侧纵向滚动时把左栏名字同步过去（左栏本身不横滚，字也不动）。</summary>
    private void OnWeaponTreeScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer sv) return;
        // 隔行底色层在 ScrollViewer 外面，纵向跟着内容走、横向不动
        if (WeaponRowBandShift != null) WeaponRowBandShift.Y = -sv.VerticalOffset;
        if (WeaponNavScroll == null) return;
        if (e.VerticalChange == 0 && e.ExtentHeightChange == 0) return;
        WeaponNavScroll.ScrollToVerticalOffset(sv.VerticalOffset);
    }

    /// <summary>
    /// 视口宽了就把整棵树等比放大一档（列步长 60→最大 80，行高、节点跟着大），
    /// 而不是只把内容往两边摊——窗口越大，格子和图标越清楚。
    /// </summary>
    private void OnWeaponTreeViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_vm is null) return;
        double avail = e.NewSize.Width;
        if (avail < 300) return;
        const int cols = 14;
        double step = Math.Clamp(avail / cols, WeaponTreeVm.BaseStep, 96);
        _vm.DbWeaponScale = step / WeaponTreeVm.BaseStep;
    }

    private static T? FindUp<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T t) return t;
            d = System.Windows.Media.VisualTreeHelper.GetParent(d);
        }
        return null;
    }

    /// <summary>配装方案里的装备行 → 打开这件防具的详情（和百科页点行是同一个面板）。</summary>
    private void OnBuildPieceDetail(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is PieceRow row && row.Piece != null)
        {
            _vm.Detail.OpenArmorPiece(row.Piece);
            e.Handled = true;
        }
    }

    /// <summary>
    /// 百科「防具套装」卡片区尺寸变化：按可用宽度决定每行几张、每张多宽（最大化后自动铺开，
    /// 不会固定 3 列留一大片空白）。只重排卡片分块，不重建卡片本身。
    /// </summary>
    private void OnDbCardSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_vm is null) return;
        if (sender is not Border host) return;
        int dbTab = _vm.DbTabIndex;
        if (dbTab != 0 && dbTab != 1) return;   // 套装卡 / 单件卡


        const double gap = 12;      // 卡片右/下的外边距
        const double minCard = 300; // 再窄就把件名挤没了
        double avail = host.ActualWidth - host.Padding.Left - host.Padding.Right - 4;
        if (avail < minCard) return;

        // 列数最多 5 列：再宽也不继续加列，改成把卡等比放大（内容跟着大，看着更清楚）
        int perRow = (int)Math.Floor((avail + gap) / (minCard + gap));
        perRow = Math.Clamp(perRow, 2, 5);
        double cardW = Math.Floor((avail + gap) / perRow) - gap;
        if (dbTab == 0) _vm.RechunkArmorCards(perRow, cardW);
        else _vm.RechunkArmorPieceCards(perRow, cardW);
    }

    /// <summary>百科·防具单件卡 → 打开这件防具的二级菜单（和表格行点击同一个面板）。</summary>
    private void OnArmorPieceCardClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ArmorPieceCard card)
        {
            _vm.Detail.OpenArmorPiece(card.Piece);
            e.Handled = true;
        }
    }

    /// <summary>百科·防具套装卡片里的部件行 → 打开这件部件的二级菜单（与表格行点击同一个面板）。</summary>
    private void OnArmorPieceRowClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ArmorPieceRow row)
        {
            // 同一时刻只亮一行：先把上一次的高亮清掉
            if (_litPieceRow is { } prev && !ReferenceEquals(prev, row)) prev.IsSelected = false;
            row.IsSelected = true;
            _litPieceRow = row;

            _vm.Detail.OpenArmorPiece(row.Piece);
            e.Handled = true;
        }
    }

    /// <summary>当前高亮的部件行（关掉详情面板时清掉）。</summary>
    private ArmorPieceRow? _litPieceRow;

    /// <summary>百科·防具套装卡片的标题行 → 打开整套详情。</summary>
    private void OnArmorSetCardClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ArmorSetCard card)
        {
            _vm.Detail.OpenArmorSet(card.Set);
            e.Handled = true;
        }
    }

    /// <summary>配装方案里的珠子行 → 打开这颗珠子的详情。</summary>
    private void OnBuildDecoDetail(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is DecoLine row && row.Info != null)
        {
            _vm.Detail.OpenDeco(row.Info);
            e.Handled = true;
        }
    }

    /// <summary>方案卡里点装备行：防具 / 武器 / 护石各自打开详情抽屉。</summary>
    private void OnBuildEquipDetail(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not EquipRow row) return;
        if (row.Piece is { } piece)
        {
            _vm.Detail.OpenArmorPiece(piece);
            e.Handled = true;
        }
        else if (row.Weapon is { } weapon)
        {
            _vm.Detail.OpenWeapon(weapon);
            e.Handled = true;
        }
        else if (row.Charm is { } charm)
        {
            _vm.Detail.OpenCharm(charm);
            e.Handled = true;
        }
    }

    /// <summary>方案卡里点孔位条上的珠子 → 打开珠子详情。</summary>
    private void OnBuildSlotDecoDetail(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is EquipSlotBar bar && bar.Info is { } info)
        {
            _vm.Detail.OpenDeco(info);
            e.Handled = true;
        }
    }

    private static T? FindAncestor<T>(DependencyObject? node) where T : DependencyObject
    {        while (node != null)
        {
            if (node is T hit) return hit;
            node = node is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(node)
                : LogicalTreeHelper.GetParent(node);
        }
        return null;
    }

    // ═════════ 配装页交互 ═════════

    // 搜索结果浮层：输入框重新拿到焦点时把已有候选再弹出来（点外面浮层自动收起）
    private void OnSkillSearchFocus(object sender, KeyboardFocusChangedEventArgs e) => _vm.Loadout.OpenSkillPicks();
    private void OnCharmSearchFocus(object sender, KeyboardFocusChangedEventArgs e) => _vm.Loadout.OpenCharmPicks();
    private void OnExcludeSearchFocus(object sender, KeyboardFocusChangedEventArgs e) => _vm.Loadout.OpenExcludePicks();
    private void OnEquipExcludeSearchFocus(object sender, KeyboardFocusChangedEventArgs e) => _vm.Loadout.OpenEquipExcludePicks();

    private void OnSkillPickClicked(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SkillPickList.SelectedItem is SkillPick pick)
        {
            _vm.Loadout.AddGoal(pick);
            SkillPickList.SelectedItem = null;
        }
    }

    private void OnCharmPickClicked(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (CharmPickList.SelectedItem is CharmPick pick)
        {
            _vm.Loadout.PickCharm(pick);
            CharmPickList.SelectedItem = null;
        }
    }

    private void OnClearWeapon(object sender, RoutedEventArgs e) => _vm.Loadout.ClearWeapon();

    private void OnExcludePickClicked(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (ExcludePickList.SelectedItem is SkillPick pick)
        {
            _vm.Loadout.AddExclude(pick);
            ExcludePickList.SelectedItem = null;
        }
    }

    private void OnExcludeRemove(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ExcludeRow row)
            _vm.Loadout.RemoveExclude(row);
    }

    private void OnEquipExcludePickClicked(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (EquipExcludePickList.SelectedItem is EquipPickRow pick)
        {
            _vm.Loadout.AddEquipExclude(pick);
            EquipExcludePickList.SelectedItem = null;
        }
    }

    private void OnEquipExcludeRemove(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ExcludeRow row)
            _vm.Loadout.RemoveEquipExclude(row);
    }

    private void OnGoalMinus(object sender, RoutedEventArgs e) => BumpGoal(sender, -1);
    private void OnGoalPlus(object sender, RoutedEventArgs e) => BumpGoal(sender, +1);

    private void BumpGoal(object sender, int delta)
    {
        if (sender is FrameworkElement fe && fe.DataContext is GoalRow row)
            _vm.Loadout.BumpGoal(row, delta);
    }

    private void OnGoalRemove(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is GoalRow row)
            _vm.Loadout.RemoveGoal(row);
    }

    private void OnGoalUp(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is GoalRow row)
            _vm.Loadout.MoveGoal(row, -1);
    }

    private void OnGoalDown(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is GoalRow row)
            _vm.Loadout.MoveGoal(row, +1);
    }

    private void OnSolveClick(object sender, RoutedEventArgs e) => _vm.Loadout.Solve();

    /// <summary>「停止计算」：搜索会在下一个检查点收工，把已经找到的方案交出来。</summary>
    private void OnCancelSolveClick(object sender, RoutedEventArgs e) => _vm.Loadout.CancelSolve();

    // ───────── 目标档位：必须 / 尽量 / 加分 ─────────

    private void OnGoalTierClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is GoalRow row)
        {
            var tier = (fe.Tag as string) switch
            {
                "Must" => GoalTier.Must,
                "Bonus" => GoalTier.Bonus,
                _ => GoalTier.Want,
            };
            _vm.Loadout.SetTier(row, tier);
        }
    }

    // ───────── 配装配置（要求预设）与已存方案 ─────────

    // 配置：只有两个按钮 —— 保存当前配置（没存过直接存「配置N」；存过弹窗选：覆盖某条 / 另存为新配置）、载入配置（开配置库）
    private void OnSavePresetClick(object sender, RoutedEventArgs e) => _vm.Loadout.SavePresetNow();
    private void OnSaveAsPresetClick(object sender, RoutedEventArgs e) => _vm.Loadout.BeginSavePreset();
    private void OnSaveAsNewPresetClick(object sender, RoutedEventArgs e) => _vm.Loadout.SaveAsNewPreset();

    private void OnOverwriteSlotClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ConfigSlotRow row)
            _vm.Loadout.OverwriteConfigSlot(row);
    }

    private void OnOpenConfigLibrary(object sender, RoutedEventArgs e) => _vm.Loadout.OpenConfigLibrary();

    private void OnCloseConfigLibrary(object sender, RoutedEventArgs e) => _vm.Loadout.CloseConfigLibrary();

    private void OnNewSlotClick(object sender, RoutedEventArgs e) => _vm.Loadout.BeginNewSlot();

    private void OnLoadSlotClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ConfigSlotRow row)
            _vm.Loadout.LoadConfigSlot(row);
    }

    private void OnRenameSlotClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ConfigSlotRow row)
            _vm.Loadout.BeginRenameSlot(row);
    }

    private void OnDeleteSlotClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ConfigSlotRow row)
            _vm.Loadout.DeleteConfigSlot(row);
    }

    private void OnConfirmPresetName(object sender, RoutedEventArgs e) => _vm.Loadout.ConfirmSavePreset();
    private void OnCancelPresetName(object sender, RoutedEventArgs e) => _vm.Loadout.CancelSavePreset();

    // ───────── 已存方案（结果卡快照）─────────

    private void OnSaveBuildClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is LoadoutCard card)
            _vm.Loadout.SaveBuild(card);
    }

    private void OnOpenBuildsLibrary(object sender, RoutedEventArgs e) => _vm.Loadout.OpenBuildsLibrary();
    private void OnCloseBuildsLibrary(object sender, RoutedEventArgs e) => _vm.Loadout.CloseBuildsLibrary();

    private void OnViewBuildClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is SavedBuild b)
            _vm.Loadout.ViewSavedBuild(b);
    }

    private void OnDeleteBuildClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is SavedBuild b)
            _vm.Loadout.DeleteBuild(b);
    }

    private void OnClearCharm(object sender, RoutedEventArgs e) => _vm.Loadout.ClearCharm();

    private void OnCloseHelp(object sender, RoutedEventArgs e) => HelpToggle.IsChecked = false;

    private void OnToggleHudOverlayClick(object sender, RoutedEventArgs e) => _vm.Hud.ToggleOverlay();

    // 悬浮窗：进入 / 退出「调整位置 / 大小」状态（解锁鼠标穿透 → 可拖顶栏移动、拖右下角缩放）
    private void OnToggleHudOverlayEditClick(object sender, RoutedEventArgs e)
    {
        if (_hudOverlay == null) return;
        bool editing = !_hudOverlay.IsEditing;
        _hudOverlay.SetEditing(editing);
        _vm.Hud.IsOverlayEditing = editing;
    }

    private void OnHudOverlayRequested(bool open)
    {
        if (open)
        {
            if (_hudOverlay == null)
            {
                _hudOverlay = new HudOverlayWindow { DataContext = _vm.Hud };
                _hudOverlay.Closed += (_, _) =>
                {
                    _hudOverlay = null;
                    _vm.Hud.IsOverlayEditing = false;
                };
            }
            _hudOverlay.Show();
        }
        else
        {
            var w = _hudOverlay;
            _hudOverlay = null;
            w?.Close();
            _vm.Hud.IsOverlayEditing = false;
        }
    }

    private void OnNavChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (sender is System.Windows.Controls.ListBox lb && lb.SelectedItem is NavItem item)
            _vm.Navigate(item.Key);
    }

    // ───────── 装备幻化页 ─────────
    private async void OnCostumeReadClick(object sender, RoutedEventArgs e)
    {
        await _vm.Costume.ReadCurrentAsync();
    }

    private async void OnCostumeApplyClick(object sender, RoutedEventArgs e)
    {
        await _vm.Costume.ApplyToGameAsync(_lastPath);
    }

    private void OnCostumeApplyPartClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is CostumeOption option)
            _vm.Costume.ApplyOptionToActive(option);
    }

    private void OnCostumeApplySetClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is CostumeOption option)
            _vm.Costume.ApplyFullSet(option);
    }

    private void OnCostumeClearClick(object sender, RoutedEventArgs e)
    {
        _vm.Costume.SetAllNothing();
    }

    private void OnCostumeSavePresetClick(object sender, RoutedEventArgs e)
    {
        _vm.Costume.SaveCurrentPreset();
    }

    private void OnCostumeLoadPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is CostumePresetVm preset)
        {
            _vm.Costume.SelectedPreset = preset;
            _vm.Costume.LoadSelectedPreset();
        }
    }

    private void OnCostumeDeletePresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is CostumePresetVm preset)
            _vm.Costume.DeletePreset(preset);
    }

    /// <summary>角色卡上的「选用这个角色」：显式的选中动作（点卡片本身也等效）。</summary>
    private void OnSelectSlotClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is SlotCard card && !card.IsEmpty)
            _vm.SelectedSlot = card;
    }

    /// <summary>珠子库存 / 配装计算页的「更换角色」：回到存档页去选，选择入口只留一个。</summary>
    private void OnGoSavePage(object sender, RoutedEventArgs e)
    {
        var item = _vm.Nav.FirstOrDefault(n => n.Key == "save");
        if (item != null) NavList.SelectedItem = item;
        else _vm.Navigate("save");
    }

    private void LoadSave(string path)
    {
        _lastPath = path;
        _vm.Load(path);
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择 SAVEDATA1000",
            Filter = "MHW 存档 (SAVEDATA1000)|SAVEDATA1000|所有文件|*.*",
        };
        if (dlg.ShowDialog(this) == true)
            LoadSave(dlg.FileName);
    }

    private void OnReloadClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_lastPath) && File.Exists(_lastPath))
            LoadSave(_lastPath);
        else
            _vm.Load("");
    }

    /// <summary>F5 和页头「刷新存档」是同一个动作。</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F5)
        {
            OnReloadClick(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    /// <summary>清空库存搜索框。</summary>
    private void OnClearDecoSearch(object sender, RoutedEventArgs e) => _vm.ClearDecoKeyword();

    /// <summary>
    /// 切换硬件/软件渲染：写入 render.config 后重启自身。
    /// ProcessRenderMode 必须在窗口创建前生效，运行时改对已存在的窗口无效。
    /// </summary>
    private void OnToggleRender(object sender, RoutedEventArgs e)
    {
        RenderModeConfig.Set(!RenderModeConfig.IsSoftware);

        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("无法定位自身可执行文件");
        var args = Environment.GetCommandLineArgs()
            .Skip(1)
            .Where(a => !a.Equals("--soft", StringComparison.OrdinalIgnoreCase)
                     && !a.Equals("--hard", StringComparison.OrdinalIgnoreCase))
            .Select(a => a.Contains(' ') ? $"\"{a}\"" : a);

        Process.Start(new ProcessStartInfo(exe, string.Join(' ', args)) { UseShellExecute = true });
        Application.Current.Shutdown();
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            LoadSave(files[0]);
    }
}

/// <summary>
/// 按宿主容器宽度取比例宽度，并夹在 [min, max]、同时给左侧正文留出 reserve。
/// ConverterParameter 形如 "0.55,330,470,330"（比例,最小,最大,留白）。
/// </summary>
public sealed class RatioWidthConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        double host = value is double d && !double.IsNaN(d) ? d : 0;
        double ratio = 0.55, min = 330, max = 470, reserve = 330;

        if (parameter is string spec)
        {
            var parts = spec.Split(',');
            if (parts.Length > 0) ratio = Num(parts[0], ratio);
            if (parts.Length > 1) min = Num(parts[1], min);
            if (parts.Length > 2) max = Num(parts[2], max);
            if (parts.Length > 3) reserve = Num(parts[3], reserve);
        }

        if (host <= 0) return max;

        double upper = Math.Max(min, Math.Min(max, host - reserve));
        double want = Math.Min(host * ratio, upper);
        return Math.Clamp(Math.Round(want), min, upper);
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();

    private static double Num(string text, double fallback)
        => double.TryParse(text.Trim(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : fallback;
}

/// <summary>
/// 比例 × 容器实际宽度 → 像素宽度（怪物 HUD 血量条 / 可捕捉线定位用）。
/// values[0] 是比例（ConverterParameter="pct" 时按百分数 0~100 处理，否则 0~1），values[1] 是容器 ActualWidth。
/// </summary>
public sealed class FractionWidthConverter : System.Windows.Data.IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        double frac = 0, total = 0;
        if (values.Length > 0)
        {
            try { frac = System.Convert.ToDouble(values[0], System.Globalization.CultureInfo.InvariantCulture); }
            catch { frac = 0; }
        }
        if (values.Length > 1)
        {
            try { total = System.Convert.ToDouble(values[1], System.Globalization.CultureInfo.InvariantCulture); }
            catch { total = 0; }
        }
        if (parameter is string s && s == "pct") frac /= 100.0;
        if (double.IsNaN(frac) || double.IsInfinity(frac)) frac = 0;
        if (double.IsNaN(total) || total <= 0) return 0.0;
        frac = Math.Clamp(frac, 0, 1);
        return frac * total;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>
/// 名称 → 图标键（AsyncIcon.Key）。ConverterParameter 是类别：weapons / armors / charms / decos / items。
/// 只拼字符串键，不在这里解码图片。
/// </summary>
public sealed class IconConverter : System.Windows.Data.IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => value is string name && parameter is string kind ? IconProvider.Key(kind, name) : "";

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>稀有度数字 → 品阶色（和护石卡「RARE N」胶囊同一套分档）。</summary>
public sealed class RarityBrushConverter : System.Windows.Data.IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        int rarity = 0;
        if (value is int i) rarity = i;
        else if (value is string s) int.TryParse(s, out rarity);
        var c = rarity switch
        {
            <= 4 => System.Windows.Media.Color.FromRgb(0x5B, 0x9B, 0xD5),
            <= 6 => System.Windows.Media.Color.FromRgb(0x9B, 0x7B, 0xE8),
            <= 8 => System.Windows.Media.Color.FromRgb(0xE0, 0xA0, 0x60),
            _ => System.Windows.Media.Color.FromRgb(0xE0, 0x65, 0x4E),
        };
        var b = new System.Windows.Media.SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}

