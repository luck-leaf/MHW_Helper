using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace MhwSave.Core;

/// <summary>
/// 装备原始 id → 自建数据库里的名字。
///
/// 存档的加工屋位图只存 id（位 n = 装备 id n），这套 id 是游戏内部的编号，
/// 与自建库（poedb / kiranico 抓的）没有直接主键。映射表由 tools/UnlockMapGen
/// 用 save-forge 的名字表生成：武器靠英文名与 weapons.json.slug 一一对应，
/// 防具靠英文名走势 + 中文名（繁转简）兜底对到套装。
///
/// 数据内嵌为 Data/unlockmap.json，运行时零外部依赖、零网络。
/// </summary>
public sealed class UnlockMap
{
    static UnlockMap? _current;

    public static UnlockMap Current => _current ??= Load();

    /// <summary>5 个部位：部位索引 → (装备 id → 我们库的件名)。</summary>
    public IReadOnlyList<IReadOnlyDictionary<int, string>> Armor { get; private init; } = Array.Empty<IReadOnlyDictionary<int, string>>();

    /// <summary>14 个武器类型：类型索引 → (武器 id → 我们库的武器名)。</summary>
    public IReadOnlyList<IReadOnlyDictionary<int, string>> Weapon { get; private init; } = Array.Empty<IReadOnlyDictionary<int, string>>();

    /// <summary>
    /// 5 个部位的幻化（Layered）外观：id → 外观名。
    /// 幻化也会在存档位图里置位，但它不是能穿出来算技能的装备，
    /// 单列出来才能让「我们库真缺」和「这本来就是外观位」区分开。
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<int, string>> ArmorLayered { get; private init; } = Array.Empty<IReadOnlyDictionary<int, string>>();

    /// <summary>加载失败原因（缺资源 / 解析失败），正常为空。</summary>
    public string Error { get; private init; } = "";

    public bool IsEmpty => Armor.Count == 0 && Weapon.Count == 0;

    public int ArmorEntryCount => Armor.Sum(m => m.Count);
    public int WeaponEntryCount => Weapon.Sum(m => m.Count);

    public string? ArmorName(int part, int id) =>
        part >= 0 && part < Armor.Count && Armor[part].TryGetValue(id, out var n) ? n : null;

    public string? WeaponName(int type, int id) =>
        type >= 0 && type < Weapon.Count && Weapon[type].TryGetValue(id, out var n) ? n : null;

    /// <summary>该位是不是幻化外观（是则返回外观名）。</summary>
    public string? ArmorLayeredName(int part, int id) =>
        part >= 0 && part < ArmorLayered.Count && ArmorLayered[part].TryGetValue(id, out var n) ? n : null;

    static UnlockMap Load()
    {
        try
        {
            using var stream = typeof(UnlockMap).Assembly
                .GetManifestResourceStream("MhwSave.Core.Data.unlockmap.json");
            if (stream == null) return new UnlockMap { Error = "内嵌资源 unlockmap.json 缺失" };

            using var doc = JsonDocument.Parse(stream);
            var root = doc.RootElement;
            return new UnlockMap
            {
                Armor = ReadMaps(root, "armor"),
                ArmorLayered = ReadMaps(root, "armorLayered"),
                Weapon = ReadMaps(root, "weapon"),
            };
        }
        catch (Exception ex)
        {
            return new UnlockMap { Error = ex.Message };
        }
    }

    static IReadOnlyDictionary<int, string>[] ReadMaps(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array)
            return Array.Empty<IReadOnlyDictionary<int, string>>();

        var list = new List<IReadOnlyDictionary<int, string>>();
        foreach (var item in arr.EnumerateArray())
        {
            var map = new Dictionary<int, string>();
            if (item.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in item.EnumerateObject())
                {
                    if (int.TryParse(prop.Name, out int id) && prop.Value.ValueKind == JsonValueKind.String)
                    {
                        string? v = prop.Value.GetString();
                        if (!string.IsNullOrWhiteSpace(v)) map[id] = v!;
                    }
                }
            }
            list.Add(map);
        }
        return list.ToArray();
    }
}

/// <summary>
/// 某个角色「加工屋真的解锁了哪些装备」——把 smithy 位图和 id 映射合起来，
/// 换成自建库里的名字集合，直接能喂给配装求解器当白名单。
/// </summary>
public sealed class UnlockedGear
{
    public static UnlockedGear Empty { get; } = new()
    {
        ArmorNames = new HashSet<string>(),
        WeaponNames = new HashSet<string>(),
    };

    /// <summary>已解锁的防具件名。</summary>
    public required IReadOnlySet<string> ArmorNames { get; init; }

    /// <summary>已解锁的武器名。</summary>
    public required IReadOnlySet<string> WeaponNames { get; init; }

    /// <summary>位图里置位的防具个数（含没映射出来的）。</summary>
    public int ArmorBitCount { get; init; }

    /// <summary>位图里置位的武器个数。</summary>
    public int WeaponBitCount { get; init; }

    /// <summary>置位但映射不到自建库的个数（联动套 / 我们库没收的套）。</summary>
    public int ArmorUnmapped { get; init; }
    public int WeaponUnmapped { get; init; }

    /// <summary>映射不到的防具位（部位序号, 装备原始 id），用来定位到底缺哪几件。</summary>
    public IReadOnlyList<(int Part, int Id)> UnmappedArmorBits { get; init; } = Array.Empty<(int, int)>();

    /// <summary>置位的是幻化外观（不是配装装备），点开加工屋看得到、但算不进配装。</summary>
    public int ArmorLayeredBits { get; init; }

    public static UnlockedGear From(CharacterSlot slot)
    {
        var map = UnlockMap.Current;
        var armor = new HashSet<string>(StringComparer.Ordinal);
        var weapons = new HashSet<string>(StringComparer.Ordinal);
        int armorBits = 0, weaponBits = 0, armorMiss = 0, weaponMiss = 0, armorLayered = 0;
        var missBits = new List<(int, int)>();

        var unlocks = slot.Unlocks;
        for (int part = 0; part < unlocks.Armor.Count; part++)
        {
            foreach (int id in unlocks.Armor[part])
            {
                armorBits++;
                if (map.ArmorName(part, id) is { } n) armor.Add(n);
                else if (map.ArmorLayeredName(part, id) != null) armorLayered++;
                else { armorMiss++; missBits.Add((part, id)); }
            }
        }

        for (int type = 0; type < unlocks.Weapons.Count; type++)
        {
            foreach (int id in unlocks.Weapons[type])
            {
                weaponBits++;
                if (map.WeaponName(type, id) is { } n) weapons.Add(n);
                else weaponMiss++;
            }
        }

        return new UnlockedGear
        {
            ArmorNames = armor,
            WeaponNames = weapons,
            ArmorBitCount = armorBits,
            WeaponBitCount = weaponBits,
            ArmorUnmapped = armorMiss,
            WeaponUnmapped = weaponMiss,
            ArmorLayeredBits = armorLayered,
            UnmappedArmorBits = missBits,
        };
    }
}
