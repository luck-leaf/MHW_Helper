using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace MhwSave.Core.Loadout;

/// <summary>
/// 派生树网格里的一格：某把武器 + 它占的列（列号越大越靠右）+ 升级来源武器名。
/// 列位直接沿用 mhdatalab.com 的派生树数据（游戏里同一行中间会被跳过的位置也保留空格），
/// 所以同一衍生里的武器不一定连号，中间空出来的格子就是原版没放武器的位置。
/// </summary>
public sealed class WeaponTreeCell
{
    public string Weapon { get; init; } = "";

    /// <summary>0 起，越大越靠右。</summary>
    public int Column { get; init; }

    /// <summary>升级来源（前置武器名），空表示这条线的起点。</summary>
    public string Previous { get; init; } = "";

    /// <summary>true = 能直接用素材打造（节点左上角挂原版锤子），false = 只能从上一把升级来。</summary>
    public bool Craft { get; init; }
}

/// <summary>派生树的一行：一个「XX衍生」+ 这一行里全部武器。</summary>
public sealed class WeaponTreeRow
{
    public string Name { get; init; } = "";
    public IReadOnlyList<WeaponTreeCell> Cells { get; init; } = Array.Empty<WeaponTreeCell>();
}

/// <summary>
/// 武器派生树的网格定位表：武器类型（中文）→ 该类型下的衍生行 → 每行里武器占第几列。
/// 数据来自 Data/weapon_tree_layout.json（由 mhdatalab.com 的 tree/weapon json 合并而来），
/// 只做位置查询，不参与任何存档解析。
/// </summary>
public static class WeaponTreeLayout
{
    private static readonly Lazy<Dictionary<string, List<WeaponTreeRow>>> Cache = new(Load);

    /// <summary>某个武器类型的全部衍生行（顺序即界面上的行序）；没有数据返回空表。</summary>
    public static IReadOnlyList<WeaponTreeRow> Rows(string? typeCn)
    {
        if (string.IsNullOrEmpty(typeCn)) return Array.Empty<WeaponTreeRow>();
        return Cache.Value.TryGetValue(typeCn, out var rows) ? rows : Array.Empty<WeaponTreeRow>();
    }

    /// <summary>有派生树定位数据的武器类型。</summary>
    public static IEnumerable<string> Types => Cache.Value.Keys;

    private static Dictionary<string, List<WeaponTreeRow>> Load()
    {
        var map = new Dictionary<string, List<WeaponTreeRow>>(StringComparer.Ordinal);
        try
        {
            using var s = typeof(WeaponTreeLayout).Assembly
                .GetManifestResourceStream("MhwSave.Core.Data.weapon_tree_layout.json");
            if (s == null) return map;
            using var doc = JsonDocument.Parse(s);
            foreach (var type in doc.RootElement.EnumerateObject())
            {
                var rows = new List<WeaponTreeRow>();
                if (!type.Value.TryGetProperty("series", out var series)) continue;
                foreach (var row in series.EnumerateArray())
                {
                    var cells = new List<WeaponTreeCell>();
                    if (row.TryGetProperty("weapons", out var ws))
                    {
                        foreach (var w in ws.EnumerateArray())
                        {
                            cells.Add(new WeaponTreeCell
                            {
                                Weapon = w.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                                Column = w.TryGetProperty("column", out var c) && c.TryGetInt32(out var ci) ? ci : 0,
                                Previous = w.TryGetProperty("prev", out var p) ? p.GetString() ?? "" : "",
                                Craft = w.TryGetProperty("craft", out var cr) && cr.ValueKind == JsonValueKind.True,
                            });
                        }
                    }
                    rows.Add(new WeaponTreeRow
                    {
                        Name = row.TryGetProperty("name", out var rn) ? rn.GetString() ?? "" : "",
                        Cells = cells,
                    });
                }
                map[type.Name] = rows;
            }
        }
        catch
        {
            // 数据缺失就当没有树，界面回落到列表
        }
        return map;
    }
}
