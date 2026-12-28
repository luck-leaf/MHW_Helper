using System;
using System.Collections.Generic;

namespace MhwSave.Core.Loadout;

/// <summary>
/// 活动 / 特典票券装备的认定。
/// <para>
/// 这类装备的门槛不在主线进度，而在「活动开没开过、票攒没攒够」，所以用角色进度估出来的
/// 稀有度上限不该拦它们 —— 一律按已解锁处理，避免「明明打了活动却配不出来」。
/// </para>
/// <para>
/// 例外是「调查团票」「调查团票·大」这两种：它们是主线任务给的进度票，
/// 拿到手本身就代表推到了那一步，所以仍然遵守稀有度上限。
/// </para>
/// </summary>
public static class ActivityTickets
{
    /// <summary>主线进度票：不做解锁放宽。</summary>
    private static readonly HashSet<string> ProgressTickets = new(StringComparer.Ordinal)
    {
        "调查团票",
        "调查团票·大",
    };

    /// <summary>名字里带「票」或「券」就算票券类素材。</summary>
    public static bool IsTicket(string? name) =>
        !string.IsNullOrEmpty(name) && (name.Contains('票') || name.Contains('券'));

    public static bool IsProgressTicket(string? name) =>
        IsTicket(name) && ProgressTickets.Contains(name!.Trim());

    /// <summary>
    /// 制作素材里含活动票 → 这件装备不受稀有度上限约束。
    /// 同时含主线进度票的（极少数混做件）按保守处理，不放宽。
    /// </summary>
    public static bool UnlocksRegardlessOfRarity(IReadOnlyList<MaterialDto>? materials)
    {
        if (materials == null || materials.Count == 0) return false;

        bool activity = false;
        foreach (var m in materials)
        {
            if (!IsTicket(m.Name)) continue;
            if (IsProgressTicket(m.Name)) return false;
            activity = true;
        }
        return activity;
    }

    /// <summary>给界面上那行小字用的一句话。</summary>
    public const string Note = "活动票券装备默认视为已解锁（调查团票除外）";
}
