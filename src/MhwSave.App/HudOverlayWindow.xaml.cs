using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using MhwSave.App.ViewModels;

namespace MhwSave.App;

/// <summary>
/// 挂在游戏窗口上的怪物血量悬浮层：
/// - 锁定状态：透明、无边框、置顶、鼠标穿透（WS_EX_TRANSPARENT），不挡游戏操作；
/// - 调整状态（HUD 页点「调整位置 / 大小」进入）：去掉鼠标穿透，拖顶栏移动、拖右下角缩放，再点「完成调整」锁定并落盘；
/// - 位置记录为相对游戏客户区左上角的偏移（物理像素），大小记录为窗口宽高（DIP），存在程序目录 hud_overlay.json；
/// - 每 120ms 跟随一次游戏窗口位置；游戏最小化 / 地图内没有大型怪物时自动隐藏。
/// </summary>
public partial class HudOverlayWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    private const double DefaultOffsetX = 16;
    private const double DefaultOffsetY = 72;
    private const double DefaultWidth = 420;
    private const double DefaultHeight = 372;
    private const double MinOverlayWidth = 460;
    private const double MinOverlayHeight = 110;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);

    private sealed class OverlayState
    {
        /// <summary>悬浮窗左上角在屏幕上的绝对坐标（物理像素）——「完成调整」时记录，下次打开按这个位置显示。</summary>
        public double? ScreenX { get; set; }
        public double? ScreenY { get; set; }
        /// <summary>旧版字段（相对游戏客户区左上角的偏移），只为兼容以前存下的配置。</summary>
        public double? OffsetX { get; set; }
        public double? OffsetY { get; set; }
        public double Width { get; set; } = DefaultWidth;
        public double Height { get; set; } = DefaultHeight;
    }

    private static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "hud_overlay.json");

    private readonly DispatcherTimer _trackTimer;
    private IntPtr _gameHwnd;
    private DateTime _nextLookup = DateTime.MinValue;
    private double _screenX;
    private double _screenY;
    private bool _screenPosInit;
    private double _legacyOffsetX = DefaultOffsetX;
    private double _legacyOffsetY = DefaultOffsetY;
    private bool _editing;
    private bool _manualDragging;
    private POINT _dragStartCursor;
    private double _dragStartScreenX;
    private double _dragStartScreenY;
    private double _minContentWidth = MinOverlayWidth;
    private double _minContentHeight = MinOverlayHeight;

    public bool IsEditing => _editing;

    public HudOverlayWindow()
    {
        InitializeComponent();
        LoadState();

        IsHitTestVisible = false;
        Focusable = false;

        SourceInitialized += (_, _) => ApplyExStyle();
        _trackTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(120),
        };
        _trackTimer.Tick += (_, _) =>
        {
            UpdateMinSize();
            SyncPosition();
        };

        // 注意：Loaded 里不要同步 Hide() —— Show() 尚未走完时 Hide 可能被随后的显示流程覆盖；
        // 延后到 dispatcher 空闲再同步一次位置 / 显隐，之后交给跟随定时器
        Loaded += (_, _) =>
        {
            Dispatcher.BeginInvoke(new Action(() => { UpdateMinSize(); SyncPosition(); }), DispatcherPriority.Background);
            _trackTimer.Start();
        };
        Closed += (_, _) =>
        {
            _trackTimer.Stop();
            SaveState();
        };
    }

    // ───────── 位置 / 大小持久化（程序目录 hud_overlay.json，位置为屏幕绝对坐标） ─────────
    private void LoadState()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return;
            var st = JsonSerializer.Deserialize<OverlayState>(File.ReadAllText(ConfigPath));
            if (st == null) return;
            if (st.ScreenX is double sx && st.ScreenY is double sy
                && !double.IsNaN(sx) && !double.IsInfinity(sx) && !double.IsNaN(sy) && !double.IsInfinity(sy))
            {
                _screenX = sx;
                _screenY = sy;
                _screenPosInit = true;
            }
            else if (st.OffsetX is double ox && st.OffsetY is double oy
                && !double.IsNaN(ox) && !double.IsInfinity(ox) && !double.IsNaN(oy) && !double.IsInfinity(oy))
            {
                // 旧配置：记的是相对游戏客户区左上角的偏移，第一次定位时换算成屏幕坐标
                _legacyOffsetX = ox;
                _legacyOffsetY = oy;
            }
            Width = Math.Max(MinOverlayWidth, st.Width);
            Height = Math.Max(MinOverlayHeight, st.Height);
        }
        catch
        {
            // 配置坏了就按默认位置大小，不影响使用
        }
    }

    private void SaveState()
    {
        try
        {
            // 以窗口此刻的真实屏幕位置为准（物理像素），避免拖动过程中的换算误差
            var my = new WindowInteropHelper(this).Handle;
            if (my != IntPtr.Zero && GetWindowRect(my, out var rect))
            {
                _screenX = rect.Left;
                _screenY = rect.Top;
                _screenPosInit = true;
            }
            var st = new OverlayState
            {
                ScreenX = Math.Round(_screenX),
                ScreenY = Math.Round(_screenY),
                Width = Math.Round(ActualWidth > 0 ? ActualWidth : Width),
                Height = Math.Round(ActualHeight > 0 ? ActualHeight : Height),
            };
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(st, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // 写盘失败（目录只读等）不弹窗，本次会话内仍可拖动调整
        }
    }

    /// <summary>第一次定位前确定屏幕坐标：优先用配置里存的屏幕位置；没有就用旧版偏移按游戏客户区换算；再没有就用默认位置。</summary>
    private void EnsureScreenPos()
    {
        if (_screenPosInit) return;
        var hwnd = FindGameWindow();
        if (hwnd != IntPtr.Zero)
        {
            var origin = new POINT { X = 0, Y = 0 };
            if (GetClientRect(hwnd, out _) && ClientToScreen(hwnd, ref origin))
            {
                _screenX = origin.X + _legacyOffsetX;
                _screenY = origin.Y + _legacyOffsetY;
                _screenPosInit = true;
                return;
            }
        }
        _screenX = _legacyOffsetX;
        _screenY = _legacyOffsetY;
        _screenPosInit = true;
    }

    // ───────── 鼠标穿透 / 可交互切换 ─────────
    private void ApplyExStyle()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        ex |= WS_EX_LAYERED | WS_EX_TOOLWINDOW;
        if (_editing)
        {
            ex &= ~(WS_EX_TRANSPARENT | WS_EX_NOACTIVATE);
        }
        else
        {
            ex |= WS_EX_TRANSPARENT | WS_EX_NOACTIVATE;
        }
        SetWindowLong(hwnd, GWL_EXSTYLE, ex);
    }

    /// <summary>进入 / 退出调整状态。调整时显示顶栏把手、外框和右下角缩放手柄；退出时恢复鼠标穿透并保存位置大小。</summary>
    public void SetEditing(bool editing)
    {
        if (_editing == editing) return;
        _manualDragging = false;
        _editing = editing;

        IsHitTestVisible = editing;
        Focusable = editing;

        var vis = editing ? Visibility.Visible : Visibility.Collapsed;
        EditBar.Visibility = vis;
        EditFrame.Visibility = vis;
        ResizeGrip.Visibility = vis;

        ApplyExStyle();
        UpdateMinSize();
        if (editing)
        {
            // 调整时确保窗口可见（没怪 / 游戏没开也允许先摆位置）
            SyncPosition();
        }
        else
        {
            SaveState();
        }
    }

    /// <summary>
    /// 按当前内容计算最小尺寸并夹紧窗口：允许放大，但不允许缩小到内容溢出 / 出现滚动条 / 文本被截断。
    /// 内容变化（怪物增减、展开部位、队伍伤害行更新）后会在跟随定时器里自动重新计算。
    /// </summary>
    private void UpdateMinSize()
    {
        if (ContentHost == null) return;
        // 宽度固定用安全下限：横向布局带星号列，DesiredSize.Width 会跟随当前窗口宽度，
        // 一旦把宽度回写就会形成“每轮 +2”的反馈循环持续变宽。
        ContentHost.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = MinOverlayWidth;
        double h = Math.Max(MinOverlayHeight, Math.Ceiling(ContentHost.DesiredSize.Height));

        if (EditBar.Visibility == Visibility.Visible)
        {
            EditBar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            h += Math.Ceiling(EditBar.DesiredSize.Height);
        }

        // 预留 2px 边框/取整误差，避免刚好卡在临界值时被裁剪
        w += 2;
        h += 2;
        _minContentWidth = w;
        _minContentHeight = h;
        MinWidth = w;
        MinHeight = h;
        if (double.IsNaN(Width) || Width < w) Width = w;
        if (double.IsNaN(Height) || Height < h) Height = h;
    }

    // 手动拖拽：按屏幕光标位移直接改屏幕坐标并 SetWindowPos（比 DragMove 稳）
    private void OnDragBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_editing || e.ChangedButton != MouseButton.Left) return;
        EnsureScreenPos();
        if (!GetCursorPos(out _dragStartCursor)) return;
        _dragStartScreenX = _screenX;
        _dragStartScreenY = _screenY;
        _manualDragging = true;
        EditBar.CaptureMouse();
        e.Handled = true;
    }

    private void OnDragBarMouseMove(object sender, MouseEventArgs e)
    {
        if (!_manualDragging) return;
        if (!GetCursorPos(out var cur)) return;
        _screenX = _dragStartScreenX + (cur.X - _dragStartCursor.X);
        _screenY = _dragStartScreenY + (cur.Y - _dragStartCursor.Y);
        SyncPosition();
    }

    private void OnDragBarMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_manualDragging) return;
        _manualDragging = false;
        EditBar.ReleaseMouseCapture();
        SaveState();
        e.Handled = true;
    }

    private void OnResizeGripDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!_editing) return;
        UpdateMinSize();
        Width = Math.Max(_minContentWidth, ActualWidth + e.HorizontalChange);
        Height = Math.Max(_minContentHeight, ActualHeight + e.VerticalChange);
    }

    private void OnResizeGripDragCompleted(object sender, DragCompletedEventArgs e) => SaveState();

    // ───────── 跟随 / 显示显隐 ─────────
    private IntPtr FindGameWindow()
    {
        if (DateTime.UtcNow < _nextLookup && _gameHwnd != IntPtr.Zero && IsWindow(_gameHwnd))
            return _gameHwnd;
        _nextLookup = DateTime.UtcNow.AddSeconds(1.5);
        _gameHwnd = IntPtr.Zero;
        try
        {
            foreach (var p in Process.GetProcessesByName("MonsterHunterWorld"))
            {
                if (p.MainWindowHandle != IntPtr.Zero)
                {
                    _gameHwnd = p.MainWindowHandle;
                    break;
                }
            }
        }
        catch
        {
            // 进程枚举失败时下次再试
        }
        return _gameHwnd;
    }

    // 显示显隐：平时只在游戏可见且地图里有大怪时显示；调整模式始终显示（即便没怪 / 游戏最小化，方便先摆好）
    // 位置用屏幕绝对坐标（下次打开沿用「完成调整」时记录的位置），不再吸附游戏客户区
    private void SyncPosition()
    {
        var vm = DataContext as MonsterHudViewModel;
        bool hasMonsters = vm != null && vm.Monsters.Count > 0;
        var hwnd = FindGameWindow();
        bool gameOk = hwnd != IntPtr.Zero && !IsIconic(hwnd) && IsWindowVisible(hwnd);

        if (!_editing && (!gameOk || !hasMonsters))
        {
            if (Visibility == Visibility.Visible) Hide();
            return;
        }

        EnsureScreenPos();
        if (Visibility != Visibility.Visible) Show();

        int x = (int)Math.Round(_screenX);
        int y = (int)Math.Round(_screenY);
        var myHwnd = new WindowInteropHelper(this).Handle;
        if (myHwnd != IntPtr.Zero)
            SetWindowPos(myHwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }
}