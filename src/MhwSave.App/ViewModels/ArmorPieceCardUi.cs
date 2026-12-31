using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Media.Imaging;
using MhwSave.Core;

namespace MhwSave.App.ViewModels;

/// <summary>百科「防具单件」的一张卡：部位图标 + 名称 / 孔位 + RARE·防御 + 所属套装 + 自带技能并排一行。
/// 卡片内容按 <see cref="ArmorPieceCardBuilder.BaseWidth"/> x <see cref="ArmorPieceCardBuilder.BaseHeight"/> 固定画，
/// 再由 XAML 的 Viewbox 按实际卡宽等比放大。</summary>
public sealed class ArmorPieceCard : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public ArmorPieceDto Piece { get; init; } = new();

    /// <summary>完整件名（保留【艳发】这类部位后缀，单件卡没有套装卡那样的上下文）。</summary>
    public string Name { get; init; } = "";

    /// <summary>「RARE 12」。</summary>
    public string RarityText { get; init; } = "";

    /// <summary>「防 170」。</summary>
    public string DefText { get; init; } = "";

    public BitmapSource? PartIcon { get; init; }

    /// <summary>镶嵌孔位（1~4 级真图标，按槽位顺序）。</summary>
    public IReadOnlyList<BitmapSource> SlotIcons { get; init; } = Array.Empty<BitmapSource>();

    public bool NoSlots => SlotIcons.Count == 0;

    /// <summary>所属套装名。</summary>
    public string SetName { get; init; } = "";

    /// <summary>所属套装的套装效果名（如「银火龙的真髓」），没有套装效果时为空。</summary>
    public string BonusName { get; init; } = "";

    public bool HasBonus => BonusName.Length > 0;

    public bool NoBonus => BonusName.Length == 0;

    /// <summary>套装效果的小六边形图标（与套装卡同一枚）。</summary>
    public BitmapSource? BonusIcon { get; init; }

    /// <summary>自带技能：并排一行显示。</summary>
    public IReadOnlyList<ArmorSkillChip> Skills { get; init; } = Array.Empty<ArmorSkillChip>();

    public bool NoSkills => Skills.Count == 0;

    public string Tip => Name
        + "\n" + SetName + (HasBonus ? " · " + BonusName : "")
        + $"\n{PartCnText} · 防 {Piece.Defense}"
        + (NoSkills ? "\n无自带词条" : "\n" + string.Join("，", Skills.Select(s => s.Name + " " + s.LvText)));

    private string PartCnText => Piece.PartCn;

    private double _width = ArmorPieceCardBuilder.BaseWidth;
    private double _height = ArmorPieceCardBuilder.BaseHeight;

    /// <summary>卡片宽度（由宿主按可用宽度均分后灌进来）。</summary>
    public double Width
    {
        get => _width;
        set
        {
            if (Math.Abs(_width - value) < 0.5) return;
            _width = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Width)));
        }
    }

    /// <summary>卡高：按卡宽等比放大，列变少时不变形。</summary>
    public double Height
    {
        get => _height;
        set
        {
            if (Math.Abs(_height - value) < 0.5) return;
            _height = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Height)));
        }
    }
}

/// <summary>一行单件卡（外层虚拟化列表按行渲染，1700 件也只实例化可见行）。</summary>
public sealed class ArmorPieceCardRow
{
    public IReadOnlyList<ArmorPieceCard> Cards { get; init; } = Array.Empty<ArmorPieceCard>();
}

/// <summary>防具单件 DTO → 卡片视图模型。</summary>
public static class ArmorPieceCardBuilder
{
    /// <summary>卡片内容的基准尺寸（XAML 里固定画这么大，再用 Viewbox 等比缩放）。</summary>
    public const double BaseWidth = 300;
    public const double BaseHeight = 104;

    public static List<ArmorPieceCard> BuildCards(IEnumerable<ArmorPieceDto> pieces)
        => pieces.Select(Build).ToList();

    public static List<ArmorPieceCardRow> Chunk(IReadOnlyList<ArmorPieceCard> cards, int perRow, double cardWidth)
    {
        if (perRow < 1) perRow = 1;
        double cardHeight = Math.Round(cardWidth * BaseHeight / BaseWidth);
        foreach (var c in cards)
        {
            c.Width = cardWidth;
            c.Height = cardHeight;
        }

        var rows = new List<ArmorPieceCardRow>((cards.Count + perRow - 1) / perRow);
        for (int i = 0; i < cards.Count; i += perRow)
            rows.Add(new ArmorPieceCardRow
            {
                Cards = new List<ArmorPieceCard>(cards.Skip(i).Take(perRow)),
            });
        return rows;
    }

    internal static ArmorPieceCard Build(ArmorPieceDto p) => new()
    {
        Piece = p,
        Name = p.Name,
        RarityText = $"RARE {p.Rarity}",
        DefText = $"防 {p.Defense}",
        PartIcon = IconProvider.Get("armors", p.Name),
        SlotIcons = p.Slots.Where(l => l >= 1).Select(l => IconProvider.SlotIcon(l))
            .Where(b => b != null).Select(b => b!).ToList(),
        SetName = p.SetName,
        BonusName = p.BonusName,
        BonusIcon = IconProvider.SetBonusIcon(),
        Skills = p.Skills.Select(k => new ArmorSkillChip
        {
            Name = k.Name,
            LvText = $"Lv{k.Level}",
            Icon = IconProvider.SkillIcon(k.Name),
        }).ToList(),
    };
}
