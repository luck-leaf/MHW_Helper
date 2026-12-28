using System;
using System.Collections.Generic;
using System.Linq;

namespace MhwSave.Core;

/// <summary>一个物品堆：物品 ID + 数量。</summary>
public readonly record struct ItemStack(uint ItemId, uint Quantity);

/// <summary>
/// 道具箱。位于角色槽内 槽首+0x1160C0，由 4 段 8 字节记录组成（Iceborne 计数）：
/// 道具 200 / 弹药 200 / 素材 1250 / 装饰品 500，每条 = u32 id + u32 数量。
/// 该偏移由「三个角色槽相对偏移完全一致」+「弹药段跨槽一致」+「装饰品 ID 落在 700-950 与 2000-2400 两簇」三重验证。
///
/// 另：箱子后面（槽首+0x11A630）的 2500 条装备记录（每条 126 字节）中，
/// 防具和武器的前 3 个 u32 孔位记录着已经镶在装备上的珠子（0xFFFFFFFF 为空）。
/// 游戏里镶在装备上的珠子不占道具箱库存，只存在装备记录里，所以可用珠子总数必须把两边合并。
/// </summary>
public sealed class ItemBox
{
    public const int OffsetInSlot = 0x1160C0;

    public const int ItemCount = 200;
    public const int AmmoCount = 200;
    public const int MaterialCount = 1250;
    public const int DecorationCount = 500;

    /// <summary>2500 条装备记录在角色槽内的偏移与步长（已用装备孔位与实际珠子等级交叉验证）。</summary>
    public const int EquipmentOffsetInSlot = 0x11A630;
    public const int EquipmentCount = 2500;
    public const int EquipmentStride = 126;
    /// <summary>装备记录内 3 个装饰品槽的偏移（相对记录起点）。</summary>
    public static readonly int[] EquipmentDecoSlotOffsets = { 24, 28, 32 };

    public IReadOnlyList<ItemStack> Items { get; }
    public IReadOnlyList<ItemStack> Ammo { get; }
    public IReadOnlyList<ItemStack> Materials { get; }

    /// <summary>道具箱内（500 条装饰品箱记录）的珠子库存。</summary>
    public IReadOnlyList<ItemStack> BoxDecorations { get; }
    /// <summary>镶嵌在已拥有装备上的珠子（按 itemId 汇总，未计空孔）。</summary>
    public IReadOnlyList<ItemStack> EquippedDecorations { get; }
    /// <summary>可用装饰品（珠子）库存：道具箱 + 已镶嵌在装备上的，ID + 数量。</summary>
    public IReadOnlyList<ItemStack> Decorations { get; }

    public int TotalDecorationCount => Decorations.Sum(d => (int)d.Quantity);

    private ItemBox(List<ItemStack> items, List<ItemStack> ammo, List<ItemStack> materials,
                    List<ItemStack> boxDecos, List<ItemStack> equippedDecos, List<ItemStack> decos)
    {
        Items = items;
        Ammo = ammo;
        Materials = materials;
        BoxDecorations = boxDecos;
        EquippedDecorations = equippedDecos;
        Decorations = decos;
    }

    public static ItemBox Read(byte[] data, AesRegion region)
    {
        int box = region.Offset + OffsetInSlot;

        static List<ItemStack> ReadSegment(byte[] d, int start, int count, int limit)
        {
            var list = new List<ItemStack>(count);
            for (int k = 0; k < count; k++)
            {
                int p = start + k * 8;
                if (p + 8 > limit) break;
                uint id = SaveCrypto.ReadUInt32(d, p);
                uint qty = SaveCrypto.ReadUInt32(d, p + 4);
                if (id == 0) continue;
                list.Add(new ItemStack(id, qty));
            }
            return list;
        }

        int limit = region.Offset + region.Length;
        int p0 = box;
        int p1 = p0 + ItemCount * 8;
        int p2 = p1 + AmmoCount * 8;
        int p3 = p2 + MaterialCount * 8;

        var boxDecos = ReadSegment(data, p3, DecorationCount, limit);
        var equippedDecos = ReadEquippedDecorations(data, region, limit);
        var combined = CombineDecorations(boxDecos, equippedDecos);

        return new ItemBox(
            ReadSegment(data, p0, ItemCount, limit),
            ReadSegment(data, p1, AmmoCount, limit),
            ReadSegment(data, p2, MaterialCount, limit),
            boxDecos,
            equippedDecos,
            combined);
    }

    /// <summary>
    /// 从 2500 条装备记录里扫出所有镶嵌中的珠子。
    /// 只读防具（category=0）与武器（category=1）的前三个孔；孔值 0xFFFFFFFF 为空，
    /// 其余值按 <see cref="DecorationCatalog.LookupByEquippedId"/> 转成箱子 itemId。
    /// 注意 0 也是合法珠子编号（珠子总表第 1 颗），不能当空孔跳过。
    /// </summary>
    static List<ItemStack> ReadEquippedDecorations(byte[] data, AesRegion region, int limit)
    {
        int start = region.Offset + EquipmentOffsetInSlot;
        int end = start + EquipmentCount * EquipmentStride;
        if (start < 0 || end > limit) return new List<ItemStack>();

        var counts = new Dictionary<uint, int>();
        for (int n = 0; n < EquipmentCount; n++)
        {
            int e = start + n * EquipmentStride;
            uint cat = SaveCrypto.ReadUInt32(data, e + 4);
            if (cat == uint.MaxValue) continue;

            uint typ = SaveCrypto.ReadUInt32(data, e + 8);
            uint id = SaveCrypto.ReadUInt32(data, e + 12);
            if (cat == 0 && typ == 0 && id == 0) continue;   // 全零空记录
            if (cat != 0 && cat != 1) continue;               // 只统计防具与武器

            foreach (int slotOff in EquipmentDecoSlotOffsets)
            {
                uint raw = SaveCrypto.ReadUInt32(data, e + slotOff);
                if (raw == uint.MaxValue) continue;
                var info = DecorationCatalog.LookupByEquippedId(raw);
                if (info == null) continue;
                uint itemId = (uint)info.Id;
                counts[itemId] = counts.GetValueOrDefault(itemId) + 1;
            }
        }

        return counts
            .OrderBy(kv => kv.Key)
            .Select(kv => new ItemStack(kv.Key, (uint)kv.Value))
            .ToList();
    }

    static List<ItemStack> CombineDecorations(List<ItemStack> box, List<ItemStack> equipped)
    {
        var counts = new Dictionary<uint, int>();
        foreach (var d in box)
            counts[d.ItemId] = counts.GetValueOrDefault(d.ItemId) + (int)d.Quantity;
        foreach (var d in equipped)
            counts[d.ItemId] = counts.GetValueOrDefault(d.ItemId) + (int)d.Quantity;

        return counts
            .Where(kv => kv.Value > 0)
            .OrderBy(kv => kv.Key)
            .Select(kv => new ItemStack(kv.Key, (uint)kv.Value))
            .ToList();
    }

    /// <summary>按数量倒序列出珠子，供界面展示。</summary>
    public IReadOnlyList<ItemStack> DecorationsByQuantity() =>
        Decorations.OrderByDescending(d => d.Quantity).ThenBy(d => d.ItemId).ToList();
}