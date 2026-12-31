using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using MhwSave.Core;

namespace MhwSave.App.ViewModels;

/// <summary>套装卡里的一枚词条：图标（按配色）+ 名 + 等级。</summary>
public sealed class ArmorSkillChip
{
    public string Name { get; init; } = "";
    public string LvText { get; init; } = "";
    public BitmapSource? Icon { get; init; }
}

/// <summary>套装技能的一档：穿够几件 → 什么效果（卡片上按行显示）。</summary>
public sealed class ArmorBonusTier
{
    /// <summary>「2件」「4件」。</summary>
    public string PiecesText { get; init; } = "";
    public string Effect { get; init; } = "";
}

/// <summary>套装卡里的一件部件行：部位图标 + 件名 + 孔位图标 + 词条，点击开二级菜单。</summary>
public sealed class ArmorPieceRow : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private bool _selected;

    /// <summary>点开二级菜单时给这一行打高亮，下次点别处 / 关面板时清掉。</summary>
    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public ArmorPieceDto Piece { get; init; } = new();
    public string Name { get; init; } = "";
    public string FullName { get; init; } = "";
    public string PartCn { get; init; } = "";
    public BitmapSource? PartIcon { get; init; }
    public IReadOnlyList<BitmapSource> SlotIcons { get; init; } = Array.Empty<BitmapSource>();
    public bool HasSlots => SlotIcons.Count > 0;
    public bool NoSlots => SlotIcons.Count == 0;
    public IReadOnlyList<ArmorSkillChip> Skills { get; init; } = Array.Empty<ArmorSkillChip>();
    public bool HasSkills => Skills.Count > 0;

    /// <summary>件名太长时给悬停提示用（这里保留带品质前缀的全名）。</summary>
    public string Tip => $"{FullName}\n{PartCn} · 防 {Piece.Defense}" + (HasSkills
        ? "\n" + string.Join("，", Skills.Select(s => s.Name + " " + s.LvText))
        : "");
}

/// <summary>一张套装卡（宽度随窗口自适应，由 <see cref="Width"/> 驱动）。</summary>
public sealed class ArmorSetCard : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public ArmorSetDto Set { get; init; } = new();
    public string Name { get; init; } = "";
    public string RarityText { get; init; } = "";
    public string DefText { get; init; } = "";
    public string BonusName { get; init; } = "";
    public bool HasBonus => BonusName.Length > 0;
    public BitmapSource? BonusIcon { get; init; }

    /// <summary>套装技能按「件数 → 效果」一档一行。</summary>
    public IReadOnlyList<ArmorBonusTier> BonusLines { get; init; } = Array.Empty<ArmorBonusTier>();

    public IReadOnlyList<ArmorPieceRow> Pieces { get; init; } = Array.Empty<ArmorPieceRow>();

    private double _width = 308;
    private double _height = 362;

    /// <summary>卡高：按卡宽等比放大（内容基准 323x380），列变少时也不变形。</summary>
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
}

/// <summary>一行卡片（外层虚拟化列表按行渲染，几百套也只实例化可见的几行）。</summary>
public sealed class ArmorSetCardRow
{
    public IReadOnlyList<ArmorSetCard> Cards { get; init; } = Array.Empty<ArmorSetCard>();
}

/// <summary>套装 DTO → 卡片视图模型。图标全部取自 IconProvider。</summary>
public static class ArmorSetCardBuilder
{
    /// <summary>卡片内容的基准尺寸（XAML 里固定画这么大，再用 Viewbox 等比缩放到实际卡宽）。</summary>
    public const double BaseWidth = 318;
    public const double BaseHeight = 388;

    /// <summary>setbonus 的 desc 里「Lv3 达人艺」的 3 其实是所需件数，不是等级。</summary>
    private static readonly Regex RankSeg = new(@"Lv(\d+)\s*([^\s，,（(]+)", RegexOptions.Compiled);

    /// <summary>把套装转成卡片（顺序与传入顺序一致；分块由调用方按列数决定）。</summary>
    public static List<ArmorSetCard> BuildCards(IEnumerable<ArmorSetDto> sets, MhwDatabase db)
        => sets.Select(s => BuildCard(s, db)).ToList();

    /// <summary>按每行 <paramref name="perRow"/> 张、卡宽 <paramref name="cardWidth"/> 分块。</summary>
    public static List<ArmorSetCardRow> Chunk(IReadOnlyList<ArmorSetCard> cards, int perRow, double cardWidth)
    {
        if (perRow < 1) perRow = 1;
        double cardHeight = Math.Round(cardWidth * BaseHeight / BaseWidth);
        foreach (var c in cards)
        {
            c.Width = cardWidth;
            c.Height = cardHeight;
        }

        var rows = new List<ArmorSetCardRow>((cards.Count + perRow - 1) / perRow);
        for (int i = 0; i < cards.Count; i += perRow)
            rows.Add(new ArmorSetCardRow
            {
                Cards = new List<ArmorSetCard>(cards.Skip(i).Take(perRow)),
            });
        return rows;
    }

    internal static ArmorSetCard BuildCard(ArmorSetDto s, MhwDatabase db)
    {
        string bonusName = "";
        var tiers = new List<ArmorBonusTier>();

        if (db.SetBonusBySetId.TryGetValue(s.Id, out var slug)
            && db.SetBonuses.TryGetValue(slug, out var bonus))
        {
            bonusName = bonus.Name;
            var segs = new List<(int Pieces, string Effect)>();
            foreach (var seg in bonus.Desc.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                var m = RankSeg.Match(seg);
                if (m.Success) segs.Add((int.Parse(m.Groups[1].Value), m.Groups[2].Value));
            }
            if (segs.Count == 0 && bonus.Ranks.Count > 0)
                segs.AddRange(bonus.Ranks.Select(r => (r.Pieces, r.Effect)));

            // 同一档位重复出现的只留一次（desc 里偶有重复段）
            var seen = new HashSet<int>();
            foreach (var (pieces, effect) in segs)
                if (seen.Add(pieces)) tiers.Add(new ArmorBonusTier { PiecesText = $"{pieces}件", Effect = effect });
        }

        return new ArmorSetCard
        {
            Set = s,
            Name = s.Name,
            RarityText = $"RARE {s.Rarity}",
            DefText = $"防 {s.DefenseSum}",
            BonusName = bonusName,
            BonusIcon = IconProvider.SetBonusIcon(),
            BonusLines = tiers,
            Pieces = s.Pieces.Select(p => BuildPiece(p)).ToList(),
        };
    }

    /// <summary>件名去掉「精英·/历战王·」这类品质前缀：部位已由图标表达，前缀只白占宽度。</summary>
    private static readonly string[] RankPrefixes = { "历战王·", "精英·" };

    internal static string StripRank(string name)
    {
        foreach (var pre in RankPrefixes)
            if (name.StartsWith(pre, StringComparison.Ordinal)) return name.Substring(pre.Length);
        return name;
    }

    private static ArmorPieceRow BuildPiece(ArmorPieceDto p) => new()
    {
        Piece = p,
        Name = StripRank(p.Name),
        FullName = p.Name,
        PartCn = p.PartCn,
        PartIcon = IconProvider.Get("armors", p.Name),
        SlotIcons = p.Slots.Where(l => l >= 1).Select(l => IconProvider.SlotIcon(l))
            .Where(b => b != null).Select(b => b!).ToList(),
        Skills = p.Skills.Select(k => new ArmorSkillChip
        {
            Name = k.Name,
            LvText = $"Lv{k.Level}",
            Icon = IconProvider.SkillIcon(k.Name),
        }).ToList(),
    };
}
