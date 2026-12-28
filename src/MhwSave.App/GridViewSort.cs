using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MhwSave.App;

/// <summary>
/// 数据库表格的一次排序状态。<see cref="Key"/> 为 null 表示「回到默认顺序」。
/// </summary>
public readonly record struct DbSortState(string? Key, bool Desc)
{
    public static readonly DbSortState None = new(null, true);
}

/// <summary>
/// 由视图模型实现：列头被点击时切换排序并重建表格。
/// 视图侧只负责「点了哪一列」，具体按什么字段排、升还是降，由视图模型决定。
/// </summary>
public interface IDbSortHost
{
    /// <summary>当前 Tab 的排序状态（切 Tab 时视图用它恢复表头上的箭头）。</summary>
    DbSortState CurrentDbSort { get; }

    /// <summary>点击某一列：同列再点切换方向，第三次回到默认顺序。返回切换后的状态。</summary>
    DbSortState ToggleDbSort(string key);
}

/// <summary>
/// 让 GridView 的列头可以点着排序。
///
/// 默认的 GridViewColumnHeader 只是个摆设（点下去什么都不会发生），
/// 而本项目的单元格全是 CellTemplate，取不到绑定路径，所以排序字段得在 XAML 里显式声明：
///
///   &lt;ListView app:GridViewSort.Enabled="True"&gt;
///     &lt;GridViewColumn Header="攻击" app:GridViewSort.Key="attack" .../&gt;
///     &lt;GridViewColumn Header="素材" .../&gt;   ← 不写 Key 的列点了没反应
///
/// 表头上的 ▲/▼ 是 <see cref="GlyphProperty"/>，由本类在点击后写入，模板里绑出来即可。
/// 排序本身不在这里做：优先级、同值兜底、默认顺序都留在视图模型里，避免两处各排一半。
/// </summary>
public static class GridViewSort
{
    // ═════════ ListView 上：是否启用 ═════════

    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(GridViewSort), new PropertyMetadata(false, OnEnabledChanged));

    public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

    public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);

    // ═════════ GridViewColumn 上：排序列的键 ═════════

    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
        "Key", typeof(string), typeof(GridViewSort), new PropertyMetadata(""));

    public static void SetKey(DependencyObject element, string value) => element.SetValue(KeyProperty, value);

    public static string GetKey(DependencyObject element) => (string)element.GetValue(KeyProperty);

    // ═════════ GridViewColumnHeader 上：方向箭头（只读，模板里绑定用）═════════

    private static readonly DependencyPropertyKey GlyphPropertyKey =
        DependencyProperty.RegisterAttachedReadOnly("Glyph", typeof(string), typeof(GridViewSort),
                                                    new PropertyMetadata(""));

    public static readonly DependencyProperty GlyphProperty = GlyphPropertyKey.DependencyProperty;

    public static string GetGlyph(DependencyObject element) => (string)element.GetValue(GlyphProperty);

    private static void SetGlyph(DependencyObject element, string value) =>
        element.SetValue(GlyphPropertyKey, value);

    // ═════════ 事件挂接 ═════════

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ListView listView)
        {
            return;
        }

        // 附加属性可能被重复设置，先摘旧的
        listView.RemoveHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnHeaderClick));
        listView.IsVisibleChanged -= OnListVisibleChanged;
        listView.Loaded -= OnListLoaded;

        if (e.NewValue is not true)
        {
            return;
        }

        // handledEventsToo: true —— 列头内部还有 ContentPresenter 参与路由，不捕获冒泡后的已处理事件容易漏
        listView.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnHeaderClick), true);

        // 切回这个 Tab / 首次出现时把上一次的排序箭头画回来（每个 Tab 的排序状态是分开记的）
        listView.IsVisibleChanged += OnListVisibleChanged;
        listView.Loaded += OnListLoaded;
    }

    private static void OnListLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ListView listView)
        {
            return;
        }

        // 先让模板把列头生成完，再往上写字；Loaded 里同步读可视树可能还只有空壳
        listView.Dispatcher.BeginInvoke(
            new Action(() =>
            {
                if (listView.DataContext is IDbSortHost host)
                {
                    ApplyGlyphs(listView, host.CurrentDbSort);
                }
            }),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static void OnListVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not ListView { IsVisible: true } listView)
        {
            return;
        }

        listView.Dispatcher.BeginInvoke(
            new Action(() =>
            {
                if (listView.DataContext is IDbSortHost host)
                {
                    ApplyGlyphs(listView, host.CurrentDbSort);
                }
            }),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static void OnHeaderClick(object sender, RoutedEventArgs e)
    {
        if (sender is not ListView listView)
        {
            return;
        }

        var header = FindHeader(e.OriginalSource as DependencyObject);
        if (header?.Column is not GridViewColumn column)
        {
            return;
        }

        string key = GetKey(column);
        if (string.IsNullOrEmpty(key))
        {
            return;                                     // 这一列没声明排序列，点了不做事
        }

        if (listView.DataContext is not IDbSortHost host)
        {
            return;
        }

        var state = host.ToggleDbSort(key);
        ApplyGlyphs(listView, state);
    }

    private static GridViewColumnHeader? FindHeader(DependencyObject? node)
    {
        while (node != null)
        {
            if (node is GridViewColumnHeader header)
            {
                return header;
            }

            node = node is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(node)
                : LogicalTreeHelper.GetParent(node);
        }

        return null;
    }

    /// <summary>当前排序列画箭头，其余列清空。没有排序时全部清空。</summary>
    private static void ApplyGlyphs(ListView listView, DbSortState state)
    {
        if (listView.View is not GridView gridView)
        {
            return;
        }

        // GridViewColumn.HeaderContainer 是 internal，拿不到；改成从可视树里捞表头，
        // 再按 header.Column 反查是哪一列。
        foreach (var header in FindHeaders(listView))
        {
            var column = header.Column;
            string glyph = column != null && state.Key != null && GetKey(column) == state.Key
                ? (state.Desc ? "↓" : "↑")
                : "";
            SetGlyph(header, glyph);
        }
    }

    private static IEnumerable<GridViewColumnHeader> FindHeaders(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is GridViewColumnHeader header)
            {
                yield return header;
            }

            foreach (var inner in FindHeaders(child))
            {
                yield return inner;
            }
        }
    }
}
