using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MhwSave.Core;

/// <summary>
/// 装饰品（珠子）目录：道具箱里的 itemId → 中文名 / 英文名 / 稀有度 / 槽位 / 词条。
/// 数据来自 mhw.poedb.tw 的饰品表（404 条，item_id 727–2275），由 tools/deco_raw 阶段的
/// /chs/decorations 列表页一次性解析为 Data/decorations.json 并作为嵌入资源打包。
/// 存档里的 itemId 与该表的 item_id 是同一套编号，无需再做偏移换算。
/// </summary>
public static class DecorationCatalog
{
    /// <summary>珠子提供的一条词条。</summary>
    public readonly record struct SkillGrant(string Name, int Level);

    /// <summary>一颗珠子的静态资料。</summary>
    public sealed record DecoInfo(
        int Id,
        string NameCn,
        string NameEn,
        int Rarity,
        int Slot,
        IReadOnlyList<SkillGrant> Skills)
    {
        /// <summary>词条条数：1 = 单词条，2 = 双词条（筛「单/双词条」用）。</summary>
        public int SkillCount => Skills.Count;
    }

    private static readonly Dictionary<uint, DecoInfo> ById = Load();

    private static Dictionary<uint, DecoInfo> Load()
    {
        var map = new Dictionary<uint, DecoInfo>(512);
        try
        {
            var asm = typeof(DecorationCatalog).Assembly;
            using var stream = asm.GetManifestResourceStream("MhwSave.Core.Data.decorations.json");
            if (stream == null) return map;

            using var doc = JsonDocument.Parse(stream);
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                int id = el.TryGetProperty("id", out var pId) ? pId.GetInt32() : 0;
                if (id <= 0) continue;

                string cn = el.TryGetProperty("cn", out var pCn) ? (pCn.GetString() ?? "") : "";
                string en = el.TryGetProperty("en", out var pEn) ? (pEn.GetString() ?? "") : "";
                int rarity = el.TryGetProperty("rarity", out var pR) ? pR.GetInt32() : 0;
                int slot = el.TryGetProperty("slot", out var pS) ? pS.GetInt32() : 0;

                var skills = new List<SkillGrant>();
                if (el.TryGetProperty("skills", out var pSk) && pSk.ValueKind == JsonValueKind.Array)
                {
                    foreach (var s in pSk.EnumerateArray())
                    {
                        string name = s.TryGetProperty("name", out var pN) ? (pN.GetString() ?? "") : "";
                        int lv = s.TryGetProperty("level", out var pL) ? pL.GetInt32() : 1;
                        if (name.Length > 0) skills.Add(new SkillGrant(name, lv));
                    }
                }

                map[(uint)id] = new DecoInfo(id, cn, en, rarity, slot, skills);
            }
        }
        catch
        {
            // 数据缺失时退化为空表，界面会显示原始 ID
        }
        return map;
    }

    /// <summary>按道具箱 itemId 查资料；未收录返回 null。</summary>
    public static DecoInfo? Lookup(uint itemId) => ById.TryGetValue(itemId, out var info) ? info : null;

    /// <summary>
    /// 按「装备记录里镶嵌的装饰品编号」查资料。
    /// 存档的 2500 条装备记录中，每个孔存的是珠子在游戏装饰品总表里的顺序号（0 起，0 也是有效珠子），
    /// 而不是道具箱的 itemId；这里按 itemId 升序的同一张表直接取下标。
    /// 实测验证：阿斯特拉领巾α+ 的 4-1-1 孔分别是 159/10/62 → 挑战珠2【4】/攻击珠【1】/速纳珠【1】；
    /// 风火轮靴α+ 的 4-2 孔是 336/35 → 超心·体力珠【4】/超心珠【2】。
    /// </summary>
    public static DecoInfo? LookupByEquippedId(uint equippedId)
    {
        var all = All;
        return equippedId < (uint)all.Count ? all[(int)equippedId] : null;
    }

    /// <summary>
    /// 按中文名查资料。配装方案里只留了珠子名（没留 id），
    /// 点开详情时要靠名字反查回资料。
    /// </summary>
    public static DecoInfo? LookupName(string? nameCn)
    {
        if (string.IsNullOrWhiteSpace(nameCn)) return null;
        _byName ??= All.GroupBy(i => i.NameCn, StringComparer.Ordinal)
                       .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        return _byName.TryGetValue(nameCn, out var info) ? info : null;
    }

    private static Dictionary<string, DecoInfo>? _byName;

    public static int Count => ById.Count;

    /// <summary>全部珠子资料（按 id 升序），供数据库页浏览。</summary>
    public static IReadOnlyList<DecoInfo> All => _all ??= ById.Values.OrderBy(i => i.Id).ToList();
    private static List<DecoInfo>? _all;

    /// <summary>表内覆盖的 id 区间，用于界面提示。</summary>
    public static (int Min, int Max) IdRange =>
        ById.Count == 0 ? (0, 0) : ((int)ById.Keys.Min(), (int)ById.Keys.Max());
}
