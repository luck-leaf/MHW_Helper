using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace MhwSave.Core.Hud;

/// <summary>一只怪物在 HUD 里需要的静态资料：GameID / em 编号 / 中文名 / 可捕捉阈值 / 五属性弱点星级。</summary>
public sealed class MonsterHudInfo
{
    public int GameId { get; init; }
    public string Em { get; init; } = "";
    public string Name { get; init; } = "";

    /// <summary>可捕捉血量阈值（百分比，如 25 表示血量 ≤25% 时可捕捉）；0 = 不可捕捉（古龙等）。</summary>
    public double CapturePercent { get; init; }
    public bool CanCapture => CapturePercent > 0;

    /// <summary>五属性弱点星级（0~3，3 最弱）。键：fire / water / thunder / ice / dragon。</summary>
    public IReadOnlyDictionary<string, int> Weaknesses { get; init; } = new Dictionary<string, int>();

    public int Star(string element) => Weaknesses.TryGetValue(element, out var s) ? s : 0;
}

/// <summary>
/// 怪物 HUD 的静态数据表（内嵌 Data/monster_hud.json，来源 HunterPie 的 MonsterData.xml + zh-cn 语言包）。
/// 提供 GameID → 资料、em 编号 → 资料 以及全部怪物列表（任务目标弱点查询用）。
/// </summary>
public static class MonsterHudCatalog
{
    private static readonly Lazy<Tables> Data = new(Load);

    private sealed class Tables
    {
        public List<MonsterHudInfo> All { get; init; } = new();
        public Dictionary<int, MonsterHudInfo> ByGameId { get; init; } = new();
        public Dictionary<string, MonsterHudInfo> ByEm { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>全部大怪（按 GameID 排好）。</summary>
    public static IReadOnlyList<MonsterHudInfo> All => Data.Value.All;

    public static bool TryGetByGameId(int gameId, out MonsterHudInfo info) =>
        Data.Value.ByGameId.TryGetValue(gameId, out info!);

    public static bool TryGetByEm(string em, out MonsterHudInfo info) =>
        Data.Value.ByEm.TryGetValue(em, out info!);

    public static MonsterHudInfo? ByName(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        return Data.Value.All.FirstOrDefault(m => m.Name == name);
    }

    public static string ElementCn(string key) => key switch
    {
        "fire" => "火",
        "water" => "水",
        "thunder" => "雷",
        "ice" => "冰",
        "dragon" => "龙",
        _ => key,
    };

    private static Tables Load()
    {
        var list = new List<MonsterHudInfo>();
        var byGameId = new Dictionary<int, MonsterHudInfo>();
        var byEm = new Dictionary<string, MonsterHudInfo>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var s = typeof(MonsterHudCatalog).Assembly
                .GetManifestResourceStream("MhwSave.Core.Data.monster_hud.json");
            if (s == null) return new Tables();
            using var doc = JsonDocument.Parse(s);
            if (!doc.RootElement.TryGetProperty("monsters", out var arr) || arr.ValueKind != JsonValueKind.Array)
                return new Tables();

            foreach (var e in arr.EnumerateArray())
            {
                var weak = new Dictionary<string, int>(StringComparer.Ordinal);
                if (e.TryGetProperty("weaknesses", out var w) && w.ValueKind == JsonValueKind.Object)
                    foreach (var p in w.EnumerateObject())
                        if (p.Value.ValueKind == JsonValueKind.Number) weak[p.Name] = p.Value.GetInt32();

                var info = new MonsterHudInfo
                {
                    GameId = e.TryGetProperty("gameId", out var g) && g.ValueKind == JsonValueKind.Number ? g.GetInt32() : 0,
                    Em = e.TryGetProperty("em", out var em) && em.ValueKind == JsonValueKind.String ? em.GetString() ?? "" : "",
                    Name = e.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "",
                    CapturePercent = e.TryGetProperty("capture", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetDouble() : 0,
                    Weaknesses = weak,
                };
                if (string.IsNullOrEmpty(info.Name)) continue;
                list.Add(info);
                // 蛮颚龙在 HunterPie 数据里 GameID = 0，但游戏内存里读出来的也是 0，照常建索引
                byGameId[info.GameId] = info;
                if (!string.IsNullOrEmpty(info.Em)) byEm[info.Em] = info;
            }
        }
        catch
        {
            // 数据缺失时返回空表，HUD 页面显示不可用，不影响其它页面
        }

        list.Sort((a, b) => a.GameId.CompareTo(b.GameId));
        return new Tables { All = list, ByGameId = byGameId, ByEm = byEm };
    }
}