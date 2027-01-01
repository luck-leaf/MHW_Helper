using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using MhwSave.Core;
using MhwSave.Core.Loadout;

namespace MhwSave.App.ViewModels;

/// <summary>派生树上的一个武器节点（位置与图标都已算好，界面只负责摆）。</summary>
public sealed class WeaponTreeNode
{
    public string Name { get; init; } = "";

    /// <summary>画布左上角坐标。</summary>
    public double X { get; init; }
    public double Y { get; init; }

    /// <summary>节点边长（随窗口档位缩放）。</summary>
    public double Size { get; init; } = 30;

    public int Column { get; init; }
    public string RarityText { get; init; } = "";

    /// <summary>节点边框色 = 稀有度色（原版节点就是靠边框颜色区分稀有度）。</summary>
    public Brush RarityBrush { get; init; } = Brushes.Gray;

    public string IconKey { get; init; } = "";

    /// <summary>属性图标键（左下角），无属性为空。</summary>
    public string ElementIconKey { get; init; } = "";

    /// <summary>属性图标边长：跟着节点放大，允许压出节点边框（原版就是标在角上）。</summary>
    public double ElementSize { get; init; } = 16;

    /// <summary>可制作锤子键（左上角），升级获得的武器为空。</summary>
    public string HammerIconKey { get; init; } = "";

    /// <summary>false = 不满足当前筛选，压暗显示。</summary>
    public bool Matched { get; init; } = true;

    public double Opacity => Matched ? 1.0 : 0.26;

    public string Tip { get; init; } = "";
}

/// <summary>一条强化连线。Points 是 "x1,y1 x2,y2 …" 的折线点串，跨行时中间多一段竖线。</summary>
public sealed class WeaponTreeEdge
{
    public string Points { get; init; } = "";
}

/// <summary>左栏的一行衍生名（不含底色，行底一条浅虚线）。</summary>
public sealed class WeaponTreeRowLabel
{
    public string Name { get; init; } = "";
    public double Y { get; init; }
    public double Height { get; init; }

    /// <summary>这一行是否铺交替底色（只铺右侧网格，左栏不铺）。</summary>
    public bool Shaded { get; init; }
}

/// <summary>顶部武器类型切换的一格。</summary>
public sealed class WeaponTypeChip
{
    public string Cn { get; init; } = "";
    public string IconKey { get; init; } = "";
    public string CountText { get; init; } = "";
}

/// <summary>一整套派生树画布：尺寸、行名、节点、连线、类型切换。</summary>
public sealed class WeaponTreeBoard
{
    public string TypeCn { get; init; } = "";
    public IReadOnlyList<WeaponTreeRowLabel> RowLabels { get; init; } = Array.Empty<WeaponTreeRowLabel>();
    public IReadOnlyList<WeaponTreeNode> Nodes { get; init; } = Array.Empty<WeaponTreeNode>();
    public IReadOnlyList<WeaponTreeEdge> Edges { get; init; } = Array.Empty<WeaponTreeEdge>();
    public IReadOnlyList<WeaponTypeChip> Types { get; init; } = Array.Empty<WeaponTypeChip>();
    public double Width { get; init; }
    public double Height { get; init; }
    public double Scale { get; init; } = 1.0;
    public string CountText { get; init; } = "";
}

/// <summary>
/// 武器派生树的构建：数据来自 Data/weapon_tree_layout.json（衍生行 + 武器列位，照 mhdatalab 的官方树），
/// 基准尺寸照该站「横向派生树」：列步长 60、行高 60、节点 30、左栏留白 10；
/// 窗口变宽时整体按档位放大（scale），不是把内容往两边拉开。
/// </summary>
public static class WeaponTreeVm
{
    public const double BaseStep = 60;
    public const double BaseRowHeight = 60;
    public const double BaseNode = 30;
    public const double PadLeft = 10;
    private const int MinColumns = 13;

    public static readonly (string Cn, string Type)[] TypeOrder =
    {
        ("大剑", "GreatSword"), ("太刀", "LongSword"), ("片手剑", "SwordShield"), ("双剑", "DualBlades"),
        ("大锤", "Hammer"), ("狩猎笛", "HuntingHorn"), ("长枪", "Lance"), ("铳枪", "Gunlance"),
        ("斩斧", "SwitchAxe"), ("盾斧", "ChargeBlade"), ("操虫棍", "InsectGlaive"),
        ("轻弩炮", "LightBowgun"), ("重弩炮", "HeavyBowgun"), ("弓", "Bow"),
    };

    private static readonly Dictionary<int, Brush> RarityBrushes = new();

    public static Brush RarityBrushOf(int rarity)
    {
        if (RarityBrushes.TryGetValue(rarity, out var hit)) return hit;
        var color = rarity switch
        {
            <= 3 => Color.FromRgb(0x80, 0x90, 0x6E),
            <= 5 => Color.FromRgb(0x4E, 0x7A, 0xAA),
            <= 8 => Color.FromRgb(0x82, 0x68, 0xAF),
            <= 10 => Color.FromRgb(0xC6, 0x9C, 0x46),
            _ => Color.FromRgb(0xC4, 0x64, 0x40),
        };
        var b = new SolidColorBrush(color);
        b.Freeze();
        RarityBrushes[rarity] = b;
        return b;
    }

    /// <summary>顶部类型切换用的一排（图标取该类型第一把武器）。</summary>
    public static IReadOnlyList<WeaponTypeChip> BuildTypes()
    {
        var db = MhwDatabase.Current;
        var list = new List<WeaponTypeChip>();
        foreach (var (cn, _) in TypeOrder)
        {
            var ws = db.Weapons.Where(w => w.TypeCn == cn).ToList();
            var first = ws.OrderBy(w => w.Rarity).ThenBy(w => w.Name).FirstOrDefault();
            list.Add(new WeaponTypeChip
            {
                Cn = cn,
                IconKey = first == null ? "" : IconProvider.Key("weapons", first.Name),
                CountText = ws.Count == 0 ? "" : ws.Count.ToString(),
            });
        }
        return list;
    }

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>
    /// 构建某个类型的派生树。
    /// scale：整体缩放档位（1.0 基准，窗口越大档位越高）；
    /// visible：满足当前筛选的武器名集合，null 表示全部满足。
    /// </summary>
    public static WeaponTreeBoard Build(string typeCn, double scale = 1.0, IReadOnlyCollection<string>? visible = null)
    {
        if (scale <= 0) scale = 1.0;
        var step = BaseStep * scale;
        // 行高只跟着放大一点点：横向放宽时格子变大就够了，行高一起猛涨会让一屏只看得到七八行
        var rowH = Math.Clamp(step, BaseRowHeight, 72);
        var node = step * 0.5;
        var padL = PadLeft;

        var db = MhwDatabase.Current;
        var byName = new Dictionary<string, WeaponDto>(StringComparer.Ordinal);
        foreach (var w in db.Weapons)
            if (w.TypeCn == typeCn && !byName.ContainsKey(w.Name)) byName[w.Name] = w;

        var rows = WeaponTreeLayout.Rows(typeCn);
        int maxCol = MinColumns - 1;

        var cellOf = new Dictionary<string, WeaponTreeCell>(StringComparer.Ordinal);
        var pos = new Dictionary<string, (int Col, int Row)>(StringComparer.Ordinal);
        var labels = new List<WeaponTreeRowLabel>(rows.Count);

        for (int r = 0; r < rows.Count; r++)
        {
            labels.Add(new WeaponTreeRowLabel
            {
                Name = rows[r].Name,
                Y = r * rowH,
                Height = rowH,
                Shaded = r % 2 == 0,
            });
            foreach (var c in rows[r].Cells)
            {
                if (c.Column > maxCol) maxCol = c.Column;
                pos[c.Weapon] = (c.Column, r);
                cellOf[c.Weapon] = c;
            }
        }

        HashSet<string>? vis = visible == null ? null : new HashSet<string>(visible, StringComparer.Ordinal);

        var nodes = new List<WeaponTreeNode>(pos.Count);
        foreach (var kv in pos)
        {
            var name = kv.Key;
            var (col, r) = kv.Value;
            byName.TryGetValue(name, out var w);
            double x = padL + col * step;
            double y = r * rowH + (rowH - node) / 2;
            var craft = cellOf.TryGetValue(name, out var cell) && cell.Craft;
            nodes.Add(new WeaponTreeNode
            {
                Name = name,
                X = x,
                Y = y,
                Size = node,
                Column = col,
                RarityText = w == null || w.Rarity <= 0 ? "" : "R" + w.Rarity,
                RarityBrush = RarityBrushOf(w?.Rarity ?? 1),
                IconKey = IconProvider.Key("weapons", name),
                ElementIconKey = w == null ? "" : IconProvider.ElementKey(w.Element),
                ElementSize = Math.Round(node * 0.54 * 2) / 2,   // 和可打造锤子同尺寸：节点 30 时约 16，全屏节点 48 时约 26
                HammerIconKey = craft ? IconProvider.CraftKey() : "",
                Matched = vis == null || vis.Contains(name),
                Tip = BuildTip(name, w, cell),
            });
        }
        nodes.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));

        var edges = new List<WeaponTreeEdge>();
        foreach (var kv in pos)
        {
            if (!cellOf.TryGetValue(kv.Key, out var cell)) continue;
            if (string.IsNullOrEmpty(cell.Previous)) continue;
            if (!pos.TryGetValue(cell.Previous, out var p)) continue;
            var (c1, r1) = p;
            var (c2, r2) = kv.Value;
            double x1 = padL + c1 * step + node / 2;
            double y1 = r1 * rowH + rowH / 2;
            double x2 = padL + c2 * step + node / 2;
            double y2 = r2 * rowH + rowH / 2;
            string pts;
            if (r1 == r2)
            {
                pts = F(x1) + "," + F(y1) + " " + F(x2) + "," + F(y2);
            }
            else
            {
                double mid = x1 + step / 2;
                pts = F(x1) + "," + F(y1) + " " + F(mid) + "," + F(y1) + " "
                      + F(mid) + "," + F(y2) + " " + F(x2) + "," + F(y2);
            }
            edges.Add(new WeaponTreeEdge { Points = pts });
        }

        var width = (maxCol + 1) * step + padL;
        var height = rows.Count * rowH;
        var total = db.Weapons.Count(x => x.TypeCn == typeCn);
        return new WeaponTreeBoard
        {
            TypeCn = typeCn,
            RowLabels = labels,
            Nodes = nodes,
            Edges = edges,
            Types = BuildTypes(),
            Width = width,
            Height = height,
            Scale = scale,
            CountText = total + " 件 · " + rows.Count + " 个衍生",
        };
    }

    private static string BuildTip(string name, WeaponDto? w, WeaponTreeCell? cell)
    {
        if (w == null) return name;
        var parts = new List<string>
        {
            w.Name,
            "R" + w.Rarity + " · 攻击 " + w.Attack,
        };
        if (!string.IsNullOrEmpty(w.Element) && !string.Equals(w.Element, "none", StringComparison.OrdinalIgnoreCase))
            parts.Add(WeaponDto.ElementCn(w.Element) + " " + w.ElementValue);
        parts.Add("会心 " + w.Affinity + "% · 孔位 " + (w.Slots.Count == 0 ? "无" : string.Join("-", w.Slots)));
        if (!string.IsNullOrEmpty(w.Predecessor)) parts.Add("← " + w.Predecessor);
        if (cell?.Craft == true) parts.Add("可直接打造");
        return string.Join("\n", parts);
    }
}
