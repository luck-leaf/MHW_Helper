using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MhwSave.Core.Hud;

/// <summary>
/// 一个游戏版本的内存偏移表（对应 HunterPie 的 address/MonsterHunterWorld.&lt;build&gt;.map）。
/// 里面是模块基址 + 全局静态地址（Address KEY 0x...）和多级指针偏移链（Offset KEY a,b,c）。
/// </summary>
public sealed class GameMemoryMap
{
    public int Version { get; init; }
    public long Base { get; set; } = 0x140000000L;

    private readonly Dictionary<string, long> _addresses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int[]> _offsets = new(StringComparer.Ordinal);

    public long GetAddress(string name) => _addresses.TryGetValue(name, out var v) ? v : 0;

    public bool HasAddress(string name) => _addresses.ContainsKey(name);

    public int[] GetOffsets(string name) => _offsets.TryGetValue(name, out var v) ? v : Array.Empty<int>();

    internal static GameMemoryMap? Parse(int version, string text)
    {
        var map = new GameMemoryMap { Version = version };
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) continue;

            if (parts[0].Equals("Address", StringComparison.OrdinalIgnoreCase))
            {
                if (TryParseLong(parts[2], out var value))
                {
                    if (parts[1].Equals("BASE", StringComparison.OrdinalIgnoreCase))
                        map.Base = value;
                    else
                        map._addresses[parts[1]] = value;
                }
            }
            else if (parts[0].Equals("Offset", StringComparison.OrdinalIgnoreCase))
            {
                var list = new List<int>();
                foreach (var seg in parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!TryParseLong(seg.Trim(), out var v)) { list.Clear(); break; }
                    list.Add(unchecked((int)v));
                }
                if (list.Count > 0) map._offsets[parts[1]] = list.ToArray();
            }
        }
        return map._addresses.Count == 0 ? null : map;
    }

    private static bool TryParseLong(string s, out long value)
    {
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return long.TryParse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}

/// <summary>内嵌的全部版本偏移表（Data/hud_maps/*.map）；当前游戏版本没有对应表时退回最新版本。</summary>
public static class GameMemoryMaps
{
    private static readonly Lazy<Dictionary<int, GameMemoryMap>> Maps = new(LoadAll);

    public static bool TryGet(int build, out GameMemoryMap map)
    {
        var all = Maps.Value;
        if (build > 0 && all.TryGetValue(build, out var exact))
        {
            map = exact;
            return true;
        }
        var latest = all.Keys.Count == 0 ? 0 : all.Keys.Max();
        if (latest != 0)
        {
            map = all[latest];
            return true;
        }
        map = null!;
        return false;
    }

    public static IReadOnlyList<int> Versions => Maps.Value.Keys.OrderBy(v => v).ToList();

    private static Dictionary<int, GameMemoryMap> LoadAll()
    {
        var result = new Dictionary<int, GameMemoryMap>();
        try
        {
            var asm = typeof(GameMemoryMaps).Assembly;
            const string prefix = "MhwSave.Core.Data.hud_maps.";
            foreach (var res in asm.GetManifestResourceNames())
            {
                if (!res.StartsWith(prefix, StringComparison.Ordinal)) continue;
                // MhwSave.Core.Data.hud_maps.MonsterHunterWorld.<build>.map
                var tail = res[prefix.Length..];
                int lastDot = tail.LastIndexOf('.');
                if (lastDot <= 0) continue;
                var head = tail[..lastDot];
                int lastUnderscore = head.LastIndexOf('.');
                var verText = lastUnderscore >= 0 ? head[(lastUnderscore + 1)..] : head;
                if (!int.TryParse(verText, out int version)) continue;

                using var s = asm.GetManifestResourceStream(res);
                if (s == null) continue;
                using var reader = new StreamReader(s);
                var parsed = GameMemoryMap.Parse(version, reader.ReadToEnd());
                if (parsed != null) result[version] = parsed;
            }
        }
        catch
        {
            // 忽略：地图缺失时由内存读取器报告不可用
        }
        return result;
    }
}