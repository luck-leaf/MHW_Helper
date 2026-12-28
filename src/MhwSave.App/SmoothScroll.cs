using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MhwSave.App;

/// <summary>
/// 让列表的鼠标滚轮滚动带上缓动，不再一格一格地硬跳。
///
/// 默认的 WPF 行为是一次滚轮直接把偏移跳到新位置（受系统「每次滚动行数」影响），
/// 表格行高又不一致（词条页一行能从 38 涨到 140），跳起来非常突兀。
/// 这里把滚动改成像素单位，并把滚轮的位移做成逐帧逼近的缓动：
/// 目标偏移立刻累加，实际偏移每帧追上 24%，约 8 帧（60Hz 下 130ms 左右）贴合。
///
/// XAML 用法：app:SmoothScroll.Enabled="True"（配合 VirtualizingPanel.ScrollUnit="Pixel"）
/// </summary>
public static class SmoothScroll
{
    /// <summary>滚轮一格的像素位移（系统一格 = 120）。</summary>
    private const double WheelStepPixels = 104;

    /// <summary>每帧追上的比例：越大越跟手，越小越飘。</summary>
    private const double EaseFactor = 0.24;

    /// <summary>离目标这么多像素以内就直接落位，避免无限逼近。</summary>
    private const double SnapThreshold = 0.6;

    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(SmoothScroll), new PropertyMetadata(false, OnEnabledChanged));

    public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

    public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);

    private sealed class State
    {
        public ScrollViewer? Viewer;

        /// <summary>动画目标；NaN 表示当前没有动画在跑。</summary>
        public double Target = double.NaN;
    }

    private static readonly ConditionalWeakTable<ScrollViewer, State> States = new();
    private static readonly List<State> Active = new();
    private static bool _hooked;

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        // 附加属性可能被重复设置，先摘掉旧的
        element.Loaded -= OnLoaded;
        element.PreviewMouseWheel -= OnPreviewMouseWheel;

        if (e.NewValue is true)
        {
            element.Loaded += OnLoaded;
            element.PreviewMouseWheel += OnPreviewMouseWheel;
            if (element.IsLoaded)
            {
                Hook(element, 1);
            }
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            // 模板刚套上时 ScrollViewer 可能还没生成，等一轮布局再找
            Hook(element, 2);
        }
    }

    private static void Hook(FrameworkElement element, int retriesLeft)
    {
        var viewer = FindViewer(element);
        if (viewer == null)
        {
            if (retriesLeft > 0 && element is FrameworkElement fe)
            {
                fe.Dispatcher.BeginInvoke(
                    new Action(() => Hook(element, retriesLeft - 1)),
                    DispatcherPriority.Loaded);
            }

            return;
        }

        var state = States.GetValue(viewer, _ => new State { Viewer = viewer });
        state.Viewer = viewer;
    }

    private static ScrollViewer? FindViewer(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer direct)
            {
                return direct;
            }

            var inner = FindViewer(child);
            if (inner != null)
            {
                return inner;
            }
        }

        return null;
    }

    private static void OnPreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (sender is not FrameworkElement element || e.Delta == 0)
        {
            return;
        }

        var viewer = FindViewer(element);
        if (viewer == null || viewer.ScrollableHeight <= 0)
        {
            // 没得滚就交给默认行为，别把事件吃掉
            return;
        }

        double step = WheelStepPixels * (e.Delta / 120.0);

        var state = States.GetValue(viewer, _ => new State { Viewer = viewer });
        state.Viewer = viewer;

        // 上一段动画还没落位时接着往上叠；已经静止就从当前位置起算
        double from = double.IsNaN(state.Target) ? viewer.VerticalOffset : state.Target;
        state.Target = Math.Clamp(from - step, 0, viewer.ScrollableHeight);

        if (!Active.Contains(state))
        {
            Active.Add(state);
        }

        EnsureHooked();
        e.Handled = true;
    }

    private static void EnsureHooked()
    {
        if (_hooked)
        {
            return;
        }

        _hooked = true;
        CompositionTarget.Rendering += OnFrame;
    }

    private static void OnFrame(object? sender, EventArgs e)
    {
        for (int i = Active.Count - 1; i >= 0; i--)
        {
            var state = Active[i];
            var viewer = state.Viewer;
            if (viewer == null || !viewer.IsVisible || double.IsNaN(state.Target))
            {
                state.Target = double.NaN;
                Active.RemoveAt(i);
                continue;
            }

            double current = viewer.VerticalOffset;
            double diff = state.Target - current;

            if (Math.Abs(diff) <= SnapThreshold)
            {
                viewer.ScrollToVerticalOffset(state.Target);
                state.Target = double.NaN;
                Active.RemoveAt(i);
            }
            else
            {
                viewer.ScrollToVerticalOffset(current + diff * EaseFactor);
            }
        }

        if (Active.Count == 0)
        {
            CompositionTarget.Rendering -= OnFrame;
            _hooked = false;
        }
    }
}
