using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace MhwSave.App;

/// <summary>
/// 自适应双栏容器：两个子区域（装备区 / 技能区）在可用宽度足够时左右并排，
/// 宽度不足时自动换成上下堆叠，避免文字和列被挤到折叠。
/// </summary>
public sealed class ResponsiveColumnsPanel : Panel
{
    public static readonly DependencyProperty MinColumnWidthProperty = DependencyProperty.Register(
        nameof(MinColumnWidth), typeof(double), typeof(ResponsiveColumnsPanel),
        new FrameworkPropertyMetadata(420d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ColumnGapProperty = DependencyProperty.Register(
        nameof(ColumnGap), typeof(double), typeof(ResponsiveColumnsPanel),
        new FrameworkPropertyMetadata(12d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty RowGapProperty = DependencyProperty.Register(
        nameof(RowGap), typeof(double), typeof(ResponsiveColumnsPanel),
        new FrameworkPropertyMetadata(12d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>单栏低于这个宽度就自动换行成上下布局。</summary>
    public double MinColumnWidth
    {
        get => (double)GetValue(MinColumnWidthProperty);
        set => SetValue(MinColumnWidthProperty, value);
    }

    /// <summary>左右并排时两栏之间的间距。</summary>
    public double ColumnGap
    {
        get => (double)GetValue(ColumnGapProperty);
        set => SetValue(ColumnGapProperty, value);
    }

    /// <summary>上下堆叠时两块之间的间距。</summary>
    public double RowGap
    {
        get => (double)GetValue(RowGapProperty);
        set => SetValue(RowGapProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        List<UIElement> children = VisibleChildren();
        if (children.Count == 0) return new Size(0, 0);

        double width = availableSize.Width;
        bool finite = !double.IsInfinity(width) && !double.IsNaN(width);
        double minWidth = Math.Max(1, MinColumnWidth);
        double columnGap = Math.Max(0, ColumnGap);
        double rowGap = Math.Max(0, RowGap);

        if (IsSideBySide(children.Count, width, finite))
        {
            double columnWidth = Math.Max(0, (width - columnGap) / 2);
            double height = 0;
            foreach (UIElement child in children)
            {
                child.Measure(new Size(columnWidth, double.PositiveInfinity));
                height = Math.Max(height, child.DesiredSize.Height);
            }
            return new Size(width, height);
        }

        double totalHeight = 0;
        double maxWidth = 0;
        for (int i = 0; i < children.Count; i++)
        {
            UIElement child = children[i];
            child.Measure(new Size(finite ? width : double.PositiveInfinity, double.PositiveInfinity));
            if (i > 0) totalHeight += rowGap;
            totalHeight += child.DesiredSize.Height;
            maxWidth = Math.Max(maxWidth, child.DesiredSize.Width);
        }
        return new Size(finite ? width : maxWidth, totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        List<UIElement> children = VisibleChildren();
        if (children.Count == 0) return finalSize;

        double width = finalSize.Width;
        double columnGap = Math.Max(0, ColumnGap);
        double rowGap = Math.Max(0, RowGap);

        if (IsSideBySide(children.Count, width, true))
        {
            double columnWidth = Math.Max(0, (width - columnGap) / 2);
            double height = 0;
            foreach (UIElement child in children)
                height = Math.Max(height, child.DesiredSize.Height);

            double x = 0;
            foreach (UIElement child in children)
            {
                child.Arrange(new Rect(x, 0, columnWidth, height));
                x += columnWidth + columnGap;
            }
            return finalSize;
        }

        double y = 0;
        foreach (UIElement child in children)
        {
            double height = child.DesiredSize.Height;
            child.Arrange(new Rect(0, y, width, height));
            y += height + rowGap;
        }
        return finalSize;
    }

    private bool IsSideBySide(int childCount, double availableWidth, bool finiteWidth)
        => childCount == 2
           && finiteWidth
           && availableWidth >= Math.Max(1, MinColumnWidth) * 2 + Math.Max(0, ColumnGap);

    private List<UIElement> VisibleChildren()
    {
        var list = new List<UIElement>(InternalChildren.Count);
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility != Visibility.Collapsed) list.Add(child);
        }
        return list;
    }
}