using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using MhwSave.Core;

namespace MhwSave.App.ViewModels;

/// <summary>
/// 百科「珠子」页的卡片版：直接复用珠子库存页那张卡（<see cref="DecoRow"/>）的形状，
/// 只是不显示持有数量，改成显示稀有度，孔位图标和词条图标照抄同一套原版素材。
/// </summary>
public sealed partial class SaveViewModel
{
    private double _dbDecoCardWidth = 176;

    /// <summary>
    /// 百科珠子卡的宽（窗口宽了就按列数把卡放大，卡里的图/字跟着摊开，而不是挤一堆小卡）。
    /// 高度按 176:112 的比例算。
    /// </summary>
    public double DbDecoCardWidth
    {
        get => _dbDecoCardWidth;
        set
        {
            if (Math.Abs(value - _dbDecoCardWidth) < 0.5) return;
            _dbDecoCardWidth = value;
            OnPropertyChanged(nameof(DbDecoCardWidth));
            OnPropertyChanged(nameof(DbDecoCardHeight));
            OnPropertyChanged(nameof(DbDecoSlotIconSize));
            OnPropertyChanged(nameof(DbDecoNameFont));
        }
    }

    public double DbDecoCardHeight => Math.Round(DbDecoCardWidth * 100.0 / 176.0);

    /// <summary>右上角孔位图标边长：卡放大时一起放大（原来 16 太小看不清是几级槽）。</summary>
    public double DbDecoSlotIconSize => Math.Round(Math.Clamp(26 * (DbDecoCardWidth / 176.0), 24, 34));

    /// <summary>珠子名字字号：卡放大时略微放大。</summary>
    public double DbDecoNameFont => Math.Round(Math.Clamp(14.5 * (DbDecoCardWidth / 176.0), 14.5, 17) * 2) / 2;

    private static DecoRow BuildDbDecoCard(DecorationCatalog.DecoInfo d)
    {
        var display = Regex.Replace(d.NameCn, @"【\d+】$", "");
        return new DecoRow
        {
            Name = d.NameCn,
            DisplayName = display,
            IdText = d.Id.ToString(),
            SlotText = d.Slot == 0 ? "—" : $"【{d.Slot}】",
            Slot = d.Slot,
            RarityText = d.Rarity == 0 ? "—" : "R" + d.Rarity,
            SkillNames = d.Skills.Select(s => s.Name).Distinct(StringComparer.Ordinal).ToArray(),
            SkillsText = d.Skills.Count == 0 ? "—" : string.Join(" / ", d.Skills.Select(s => $"{s.Name} Lv{s.Level}")),
            QtyText = "",
            Quantity = 0,
            Mapped = true,
            Icon = IconProvider.Get("decos", d.NameCn),
            SlotIcons = d.Slot < 1
                ? Array.Empty<BitmapSource>()
                : new[] { IconProvider.SlotIcon(d.Slot) }.Where(b => b != null).Select(b => b!).ToArray(),
            Skills = d.Skills.Select(k => new DecoSkillChip
            {
                Name = k.Name,
                LvText = $"Lv{k.Level}",
                Icon = IconProvider.SkillIcon(k.Name),
            }).ToArray(),
        };
    }
}
