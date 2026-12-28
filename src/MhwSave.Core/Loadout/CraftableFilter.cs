using System.Reflection;
using System.Text.Json;

namespace MhwSave.Core.Loadout;

/// <summary>
/// 「素材够就能做」的判定（辅助口径，不再是「已解锁」的主判据）。
///
/// 主判据改成了存档里的加工屋位图（见 <see cref="SmithyUnlocks"/> / <see cref="UnlockedGear"/>），
/// 它记录「装备有没有出现在铁匠铺列表里」，不受素材用掉的影响。
/// 这里保留「素材箱是否够做」的判断，只用于诊断与对照：
/// 素材箱存的是游戏道具 id，靠 Data/itemnames.json 翻成中文名，再和装备材料表比对；
/// 该表只覆盖素材段（约 980 条），后期独占素材没有映射，会被判成「做不出来」。
/// </summary>
public static class CraftableFilter
{
    static Dictionary<int, string>? _names;

    /// <summary>游戏道具 id → 中文名。只覆盖素材段。</summary>
    public static IReadOnlyDictionary<int, string> ItemNames => _names ??= LoadNames();

    static Dictionary<int, string> LoadNames()
    {
        var asm = Assembly.GetExecutingAssembly();
        using var s = asm.GetManifestResourceStream("MhwSave.Core.Data.itemnames.json");
        if (s is null) return new Dictionary<int, string>();
        try
        {
            using var doc = JsonDocument.Parse(s);
            var d = new Dictionary<int, string>(doc.RootElement.GetArrayLength());
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                if (e.GetArrayLength() < 2) continue;
                d[e[0].GetInt32()] = e[1].GetString() ?? "";
            }
            return d;
        }
        catch
        {
            return new Dictionary<int, string>();
        }
    }

    /// <summary>素材箱 → 「中文名 → 数量」。同名合并，没名字的道具丢掉。</summary>
    public static Dictionary<string, int> StockOf(ItemBox box)
    {
        var names = ItemNames;
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var m in box.Materials)
        {
            if (m.Quantity == 0) continue;
            if (!names.TryGetValue((int)m.ItemId, out var name) || string.IsNullOrEmpty(name)) continue;
            d[name] = d.TryGetValue(name, out int have) ? have + (int)m.Quantity : (int)m.Quantity;
        }
        return d;
    }

    /// <summary>这件东西现在做得出来吗：材料清单每一项在库存里都够数。没有材料数据的当「做不出来」。</summary>
    public static bool CanCraft(IReadOnlyList<MaterialDto>? mats, IReadOnlyDictionary<string, int> stock)
    {
        if (mats is null || mats.Count == 0) return false;
        foreach (var m in mats)
        {
            if (string.IsNullOrWhiteSpace(m.Name)) continue;
            if (!stock.TryGetValue(m.Name, out int have) || have < m.Qty) return false;
        }
        return true;
    }

    /// <summary>当前做得出的防具件名集合。</summary>
    public static HashSet<string> ArmorNames(MhwDatabase db, IReadOnlyDictionary<string, int> stock)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var piece in db.AllArmorPieces)
            if (piece.Materials.Count > 0 && CanCraft(piece.Materials, stock)) set.Add(piece.Name);
        return set;
    }

    /// <summary>当前做得出的护石名集合。</summary>
    public static HashSet<string> CharmNames(MhwDatabase db, IReadOnlyDictionary<string, int> stock)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in db.Charms)
            if (c.Materials.Count > 0 && CanCraft(c.Materials, stock)) set.Add(c.Name);
        return set;
    }
}
