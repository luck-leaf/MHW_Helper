using System;
using System.Text;

namespace MhwSave.Core;

/// <summary>
/// 一个角色槽的基础信息。字段偏移已用真实存档验证：
/// 名字 +0x04（64 字节 UTF-8，NUL 结尾）、HR +0x44、MR +0x48、金币 +0x4C、
/// 研究点 +0x50、跳 8 字节、游戏时长(秒) +0x5C。
/// </summary>
public sealed record CharacterSlot(
    int SlotNumber,
    int RegionOffset,
    string Name,
    uint HunterRank,
    uint MasterRank,
    uint Zeni,
    uint ResearchPoints,
    uint PlaytimeSeconds,
    ItemBox Box)
{
    public const int NameOffset = 0x04;
    public const int NameSize = 64;
    public const int HunterRankOffset = 0x44;
    public const int MasterRankOffset = 0x48;
    public const int ZeniOffset = 0x4C;
    public const int ResearchPointsOffset = 0x50;
    public const int PlaytimeOffset = 0x5C;

    /// <summary>时长 0 秒视为空槽（新档默认槽也有名字 PLAYER 1）。</summary>
    public bool IsEmpty => PlaytimeSeconds == 0;

    /// <summary>加工屋解锁位图（2025 版存档）：哪些装备已经在铁匠铺列表里出现过。</summary>
    public SmithyUnlocks Unlocks { get; init; } = SmithyUnlocks.Empty;

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "(未命名)" : Name;

    public string PlaytimeText
    {
        get
        {
            var t = TimeSpan.FromSeconds(PlaytimeSeconds);
            return $"{(int)t.TotalHours} 小时 {t.Minutes} 分";
        }
    }

    public static CharacterSlot Read(byte[] data, AesRegion region)
    {
        int o = region.Offset;
        int len = 0;
        while (len < NameSize && data[o + NameOffset + len] != 0) len++;
        string name = Encoding.UTF8.GetString(data, o + NameOffset, len);

        var slot = new CharacterSlot(
            region.Slot,
            o,
            name,
            SaveCrypto.ReadUInt32(data, o + HunterRankOffset),
            SaveCrypto.ReadUInt32(data, o + MasterRankOffset),
            SaveCrypto.ReadUInt32(data, o + ZeniOffset),
            SaveCrypto.ReadUInt32(data, o + ResearchPointsOffset),
            SaveCrypto.ReadUInt32(data, o + PlaytimeOffset),
            ItemBox.Read(data, region));

        return slot with { Unlocks = SmithyUnlocks.Read(data, o) };
    }

    public string Describe() => IsEmpty
        ? $"[slot{SlotNumber}] 空槽（PLAYER 1 默认位，时长 0）"
        : $"[slot{SlotNumber}] {DisplayName}  HR {HunterRank} / MR {MasterRank}  " +
          $"金币 {Zeni:N0}  研究点 {ResearchPoints:N0}  时长 {PlaytimeText}  " +
          $"珠子 {Box.Decorations.Count} 种 素材 {Box.Materials.Count} 种  " +
          $"加工屋已解锁 防具 {Unlocks.ArmorCount} 件 / 武器 {Unlocks.WeaponCount} 把";
}
