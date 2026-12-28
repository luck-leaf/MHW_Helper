using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace MhwSave.App;

/// <summary>
/// 让 GridView 的列宽随窗口宽度按「数据密度权重」重新分配。
///
/// 默认的 GridView 行为是：列宽写死，多出来的宽度全给最后一列（或者干脆不撑满），
/// 于是把窗口拉宽时只有最右一列变胖，信息密度高的列反而还是挤在一起。
/// 这里改成：每列声明一个权重（以及可选的最小宽度），窗口变化时按权重分工整行宽度，
/// 权重低的列（稀有度、件数、攻击力）几乎不变，权重高的列（技能、材料）吸收多出来的空间。
///
/// XAML 用法：
///   app:GridViewAutoLayout.Weights="212:3, 70:0.7, 46:0.45, 300:4, 196:2"
/// 每一项是「最小宽度:权重」，也可以只写权重。
/// </summary>
public static class GridViewAutoLayout
{
    /// <summary>给垂直滚动条预留的宽度，避免 Auto 滚动条出现时列宽被挤到换行。</summary>
    private const double ScrollBarReserve = 14;

    /// <summary>
    /// 行模板里 GridViewRowPresenter 自己带 Margin="8,0,4,0"，再加上 ListView 的边框，
    /// 这里预留 16，否则列宽总和会比内容区多出一截，最后一列（ID/条件）右边缘被裁掉。
    /// </summary>
    private const double HorizontalReserve = 16;

    private sealed class ColumnSpec
    {
        public double Min;
        public double Weight;
    }

    public static readonly DependencyProperty WeightsProperty = DependencyProperty.RegisterAttached(
        "Weights", typeof(string), typeof(GridViewAutoLayout), new PropertyMetadata(null, OnWeightsChanged));

    public static void SetWeights(DependencyObject element, string value) => element.SetValue(WeightsProperty, value);

    public static string GetWeights(DependencyObject element) => (string)element.GetValue(WeightsProperty);

    private static void OnWeightsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ListView listView)
        {
            return;
        }

        // 附加属性可能被重复设置，先摘掉旧的事件避免重复计算
        listView.SizeChanged -= OnListViewSizeChanged;
        listView.Loaded -= OnListViewLoaded;

        if (e.NewValue is string spec && !string.IsNullOrWhiteSpace(spec))
        {
            listView.SizeChanged += OnListViewSizeChanged;
            listView.Loaded += OnListViewLoaded;
            Apply(listView);
        }
    }

    private static void OnListViewLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ListView listView)
        {
            // 布局还没走完时 ViewportWidth 是 0，等一轮再量一次，
            // 这样垂直滚动条出现/消失后的宽度也能算准。
            listView.Dispatcher.BeginInvoke(
                new Action(() => Apply(listView)),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private static void OnListViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is ListView listView && e.WidthChanged)
        {
            Apply(listView);
            listView.Dispatcher.BeginInvoke(
                new Action(() => Apply(listView)),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private static void Apply(ListView listView)
    {
        if (listView.View is not GridView gridView)
        {
            return;
        }

        var specs = Parse(GetWeights(listView));
        if (specs.Count == 0 || specs.Count != gridView.Columns.Count)
        {
            // 声明和实际列数对不上时宁可不改，避免把列宽搞乱
            return;
        }

        // 用 ListView 自身宽度减去「垂直滚动条实际宽度」，比读 ScrollViewer.ViewportWidth 稳：
        // 后者在首次布局、虚拟化回收等时机会给出偏小的中间值，导致所有列被等比压缩。
        double available = listView.ActualWidth - GetVerticalScrollBarWidth(listView) - HorizontalReserve;
        if (available < 120)
        {
            return;
        }

        var widths = Distribute(specs, available);
        for (int i = 0; i < widths.Length; i++)
        {
            double w = Math.Round(widths[i]);
            if (Math.Abs(gridView.Columns[i].Width - w) > 0.5)
            {
                gridView.Columns[i].Width = w;
            }
        }
    }

    /// <summary>
    /// 取当前实际占位的垂直滚动条宽度：没滚动条时返回 0，这样列宽可以正好铺满到底。
    /// </summary>
    private static double GetVerticalScrollBarWidth(DependencyObject root)
    {
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is ScrollBar sb && sb.Orientation == Orientation.Vertical)
            {
                return sb.Visibility == Visibility.Visible && sb.ActualWidth > 0 ? sb.ActualWidth : 0;
            }

            double inner = GetVerticalScrollBarWidth(child);
            if (inner > 0)
            {
                return inner;
            }
        }

        return 0;
    }

    /// <summary>
    /// 固定最小宽度先落袋，剩余宽度按权重分；分的过程中若某列低于它的最小宽度就锁住，
    /// 再拿剩下的宽度重分，最多迭代列数次即可收敛。
    /// </summary>
    private static double[] Distribute(List<ColumnSpec> specs, double available)
    {
        int n = specs.Count;
        var result = new double[n];
        var locked = new bool[n];

        double minSum = 0;
        foreach (var s in specs)
        {
            minSum += Math.Max(0, s.Min);
        }

        // 容器比所有最小宽度之和还窄时，按最小宽度等比压缩，保证不出横向滚动条
        if (minSum >= available)
        {
            double scale = minSum <= 0 ? 1 : available / minSum;
            for (int i = 0; i < n; i++)
            {
                result[i] = Math.Max(24, specs[i].Min * scale);
            }

            return result;
        }

        for (int pass = 0; pass < n; pass++)
        {
            double free = available;
            double weightSum = 0;
            for (int i = 0; i < n; i++)
            {
                if (locked[i])
                {
                    free -= result[i];
                }
                else
                {
                    weightSum += Math.Max(0.0001, specs[i].Weight);
                }
            }

            if (weightSum <= 0)
            {
                break;
            }

            bool anyLocked = false;
            for (int i = 0; i < n; i++)
            {
                if (locked[i])
                {
                    continue;
                }

                double share = free * (Math.Max(0.0001, specs[i].Weight) / weightSum);
                if (share < specs[i].Min)
                {
                    result[i] = specs[i].Min;
                    locked[i] = true;
                    anyLocked = true;
                }
                else
                {
                    result[i] = share;
                }
            }

            if (!anyLocked)
            {
                break;
            }
        }

        return result;
    }

    private static List<ColumnSpec> Parse(string? text)
    {
        var list = new List<ColumnSpec>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return list;
        }

        foreach (var raw in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = raw.Split(':', StringSplitOptions.TrimEntries);
            var spec = new ColumnSpec { Min = 0, Weight = 1 };

            if (parts.Length == 1)
            {
                if (double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double w))
                {
                    spec.Weight = w;
                }
                else
                {
                    return new List<ColumnSpec>();
                }
            }
            else if (parts.Length == 2)
            {
                if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double min) ||
                    !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double weight))
                {
                    return new List<ColumnSpec>();
                }

                spec.Min = min;
                spec.Weight = weight;
            }
            else
            {
                return new List<ColumnSpec>();
            }

            list.Add(spec);
        }

        return list;
    }
}
