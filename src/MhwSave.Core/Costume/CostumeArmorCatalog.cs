using System.Reflection;
using System.Text.Json;

namespace MhwSave.Core.Costume;

/// <summary>一个可幻化的外观（对应游戏内存里的装备外观 ID）。</summary>
public sealed class CostumeOption
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>可替换部位掩码：1 头、2 胸、4 腕、8 腰、16 腿。</summary>
    public int Mode { get; init; }

    public bool IsFullSet => Mode == 31;

    public string KindText => IsFullSet ? "整套" : "单件";

    public string PartsText
    {
        get
        {
            if (IsFullSet) return "整套";
            var parts = new List<string>(5);
            for (int i = 0; i < CostumeArmorCatalog.PartShortNames.Length; i++)
                if ((Mode & (1 << i)) != 0) parts.Add(CostumeArmorCatalog.PartShortNames[i]);
            return parts.Count == 0 ? "—" : string.Join("/", parts);
        }
    }

    public bool Supports(int partIndex) => partIndex is >= 0 and < 5 && (Mode & (1 << partIndex)) != 0;

    public override string ToString() => Name;
}

/// <summary>
/// 幻化外观表：名称与 ID 取自 MHW Costume Armor 的简体中文数据，
/// 与游戏内存里的 5 个 uint 外观值一一对应。
/// </summary>
public static class CostumeArmorCatalog
{
    public const uint NothingId = 0xFFFFFFFF;

    public static readonly string[] PartShortNames = { "头", "胸", "腕", "腰", "腿" };
    public static readonly string[] PartFullNames = { "头部", "胸部", "腕部", "腰部", "腿部" };

    private sealed class Dto
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int Mode { get; set; }
    }

    private static readonly Lazy<(Dictionary<uint, CostumeOption> ById, IReadOnlyList<CostumeOption> Display)> Data = new(Load);

    private static (Dictionary<uint, CostumeOption> ById, IReadOnlyList<CostumeOption> Display) Load()
    {
        var asm = Assembly.GetExecutingAssembly();
        using var s = asm.GetManifestResourceStream("MhwSave.Core.Data.costumes.json");
        var list = new List<CostumeOption>();
        if (s != null)
        {
            var dto = JsonSerializer.Deserialize<List<Dto>>(s, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (dto != null)
            {
                foreach (var d in dto)
                {
                    if (d.Id <= 0 || d.Mode <= 0 || string.IsNullOrWhiteSpace(d.Name)) continue;
                    list.Add(new CostumeOption { Id = d.Id, Name = d.Name.Trim(), Mode = d.Mode });
                }
            }
        }

        var byId = new Dictionary<uint, CostumeOption>(list.Count);
        foreach (var o in list) byId[(uint)o.Id] = o;

        // 数据里有少量同模型、不同内部 ID 的重复项（低/高阶各一份），界面只展示一份，保留较新的 ID。
        var display = list
            .GroupBy(o => (o.Name, o.Mode))
            .Select(g => g.OrderByDescending(o => o.Id).First())
            .OrderByDescending(o => o.IsFullSet)
            .ThenBy(o => o.Id)
            .ToList();

        return (byId, display);
    }

    /// <summary>界面展示用的去重外观列表：整套在前，单件在后，同组按原表顺序。</summary>
    public static IReadOnlyList<CostumeOption> DisplayOptions => Data.Value.Display;

    public static CostumeOption? Find(uint id) => Data.Value.ById.TryGetValue(id, out var o) ? o : null;

    public static bool IsKnownId(uint id) => Data.Value.ById.ContainsKey(id);

    public static string NameOf(uint id)
    {
        if (id == NothingId) return "实际装备（不幻化）";
        return Find(id)?.Name ?? $"未识别外观 #{id}";
    }

    public static string Describe(uint id)
    {
        if (id == NothingId) return "实际装备（不幻化）";
        var o = Find(id);
        return o == null ? $"未识别外观 #{id}" : $"{o.Name} · {o.PartsText}";
    }
}
