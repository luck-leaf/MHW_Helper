using System;
using System.Collections.Generic;
using System.Linq;

namespace MhwSave.Core;

/// <summary>
/// 加工屋解锁位图（2025 补丁后的存档格式）。位置：槽内 0x1A4394，共 2384 字节。
///
/// 布局：14 个武器位图（每类 64 字节 = 512 位，从 0x000 起，按 i*0x40 排列）
///       + 5 个防具位图（每个部位 128 字节 = 1024 位，从 0x380 起，按 0x380 + i*0x80 排列）。
/// 位含义：位 n = 装备原始 id n，字节内低位在前（bit = arr[n&gt;&gt;3] &gt;&gt; (n&amp;7) &amp; 1）。
///
/// 已用真实存档验证：装备箱里已拥有的防具 45/45 位为 1（守护者α+ id520 按游戏数据永不置位），
/// 武器箱里位=0 的只是开局赠品（初始大剑/片手剑等）。
/// </summary>
public sealed class SmithyUnlocks
{
    /// <summary>smithy 区块在槽内的偏移。</summary>
    public const int OffsetInSlot = 0x1A4394;

    /// <summary>smithy 区块长度。</summary>
    public const int Size = 2384;

    public const int WeaponTypeCount = 14;
    public const int ArmorPartCount = 5;
    public const int WeaponBitmapStride = 0x40;
    public const int ArmorBitmapOffset = 0x380;
    public const int ArmorBitmapStride = 0x80;
    public const int WeaponBitCount = 512;
    public const int ArmorBitCount = 1024;

    /// <summary>武器类型顺序（与位图顺序一致，也是数据库 TypeOrder 的顺序）。</summary>
    public static readonly string[] WeaponTypeNames =
    {
        "大剑", "片手剑", "双剑", "太刀", "大锤", "狩猎笛", "长枪",
        "铳枪", "斩斧", "盾斧", "操虫棍", "轻弩炮", "重弩炮", "弓",
    };

    /// <summary>防具部位顺序（与位图顺序一致）。</summary>
    public static readonly string[] ArmorPartNames = { "头", "胸", "腕", "腰", "腿" };

    public static SmithyUnlocks Empty { get; } = CreateEmpty();

    /// <summary>5 个部位各自已解锁的装备 id 集合。</summary>
    public IReadOnlyList<HashSet<int>> Armor { get; }

    /// <summary>14 个武器类型各自已解锁的武器 id 集合。</summary>
    public IReadOnlyList<HashSet<int>> Weapons { get; }

    private SmithyUnlocks(HashSet<int>[] armor, HashSet<int>[] weapons)
    {
        Armor = armor;
        Weapons = weapons;
    }

    private static SmithyUnlocks CreateEmpty()
    {
        var armor = new HashSet<int>[ArmorPartCount];
        for (int i = 0; i < armor.Length; i++) armor[i] = new HashSet<int>();
        var weapons = new HashSet<int>[WeaponTypeCount];
        for (int i = 0; i < weapons.Length; i++) weapons[i] = new HashSet<int>();
        return new SmithyUnlocks(armor, weapons);
    }

    public int ArmorCount => Armor.Sum(a => a.Count);
    public int WeaponCount => Weapons.Sum(w => w.Count);

    /// <summary>从已解密的存档里读某个槽（<paramref name="slotOffset"/> = 槽起点，如 0x3010D8）。</summary>
    public static SmithyUnlocks Read(byte[] data, int slotOffset)
    {
        int baseOffset = slotOffset + OffsetInSlot;
        if (baseOffset < 0 || baseOffset + Size > data.Length) return Empty;

        var armor = new HashSet<int>[ArmorPartCount];
        for (int i = 0; i < ArmorPartCount; i++)
            armor[i] = ReadBits(data, baseOffset + ArmorBitmapOffset + i * ArmorBitmapStride, ArmorBitCount);

        var weapons = new HashSet<int>[WeaponTypeCount];
        for (int i = 0; i < WeaponTypeCount; i++)
            weapons[i] = ReadBits(data, baseOffset + i * WeaponBitmapStride, WeaponBitCount);

        return new SmithyUnlocks(armor, weapons);
    }

    private static HashSet<int> ReadBits(byte[] data, int offset, int bitCount)
    {
        var set = new HashSet<int>();
        for (int bit = 0; bit < bitCount; bit++)
            if (((data[offset + (bit >> 3)] >> (bit & 7)) & 1) != 0)
                set.Add(bit);
        return set;
    }
}
