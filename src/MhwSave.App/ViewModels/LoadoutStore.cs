using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using MhwSave.Core.Loadout;

namespace MhwSave.App.ViewModels;

// ═══════════════════════════════════════════════════════════════
//  配装配置的本地存档
//  ── Presets：配装「要求」预设（目标技能 + 档位 + 武器/护石/排除/取向/稀有度）
//  ── Builds ：某次算出来的「装备方案」快照，可存多套，随时调回来看
//  文件位置：程序所在的同一个目录，loadouts.json（跟程序走，整个文件夹拷走就带走配置）
// ═══════════════════════════════════════════════════════════════

/// <summary>预设里的一条目标技能。</summary>
public sealed class PresetGoal
{
    public string Skill { get; set; } = "";
    public int Level { get; set; } = 1;
    public GoalTier Tier { get; set; } = GoalTier.Want;
}

/// <summary>一套配装要求预设。</summary>
public sealed class LoadoutPreset
{
    public string Name { get; set; } = "";
    public List<PresetGoal> Goals { get; set; } = new();
    public string Weapon { get; set; } = "";
    public string Charm { get; set; } = "";
    public List<string> Excludes { get; set; } = new();
    /// <summary>排除的装备（防具 / 护石名）：票券装备一时做不出来、或就是不想穿某件。</summary>
    public List<string> ExcludedPieces { get; set; } = new();
    /// <summary>0 = 装备优先，1 = 珠子优先。</summary>
    public int Mode { get; set; }
    public int MaxRarity { get; set; } = 12;
    public bool UseOwned { get; set; } = true;
    public string UpdatedText { get; set; } = "";

    /// <summary>列表里那一行说明，如「必须 2 · 尽量 1 · 加分 1 · 装备优先」。</summary>
    public string SummaryText
    {
        get
        {
            if (Goals.Count == 0) return "（空预设）";
            int must = Goals.Count(g => g.Tier == GoalTier.Must);
            int want = Goals.Count(g => g.Tier == GoalTier.Want);
            int bonus = Goals.Count(g => g.Tier == GoalTier.Bonus);
            var parts = new List<string>();
            if (must > 0) parts.Add($"必须 {must}");
            if (want > 0) parts.Add($"尽量 {want}");
            if (bonus > 0) parts.Add($"加分 {bonus}");
            return string.Join(" · ", parts) + (Mode == 1 ? " · 珠子优先" : " · 装备优先");
        }
    }

    public string GoalLine => Goals.Count == 0
        ? "还没设目标"
        : string.Join("  ", Goals.Select(g =>
            g.Skill + g.Level + (g.Tier == GoalTier.Must ? "(必)" : g.Tier == GoalTier.Bonus ? "(加)" : "")));

    public override string ToString() => Name;
}

/// <summary>方案里的一件防具（快照）。</summary>
public sealed class SavedPiece
{
    public string Part { get; set; } = "";
    public string Name { get; set; } = "";
    public string Slot { get; set; } = "";
    public string Skill { get; set; } = "";
    public string SetTag { get; set; } = "";
}

/// <summary>方案里的一条珠子（快照）。</summary>
public sealed class SavedDeco
{
    public string Host { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>珠子本名（不带孔位/加成），用来取图标与详情；旧存档没有这个字段时从 Text 里取。</summary>
    public string IconName { get; set; } = "";
    /// <summary>实际插入的孔位等级（低等级珠子可以插进高等级孔，不能只按珠子自身等级还原）；旧存档为 0。</summary>
    public int SlotLevel { get; set; }
}

/// <summary>方案里的一个技能徽章（快照）。</summary>
public sealed class SavedPill
{
    public string Text { get; set; } = "";
    public bool Met { get; set; }
    public bool Miss { get; set; }
    public bool SetBonus { get; set; }
}

/// <summary>方案里的技能状态行快照（图标 + 等级格 + 等级 N）。</summary>
public sealed class SavedSkill
{
    public string Name { get; set; } = "";
    public int Level { get; set; }
    public int MaxLevel { get; set; } = 1;
    public int Target { get; set; }
    public bool IsGoal { get; set; }
    public bool Met { get; set; } = true;
    public bool IsSetBonus { get; set; }
    public string Tip { get; set; } = "";
}

/// <summary>保存下来的装备方案（界面卡片的快照，不依赖求解器）。</summary>
public sealed class SavedBuild
{
    public string Name { get; set; } = "";
    public string SavedText { get; set; } = "";
    public string Badge { get; set; } = "";
    /// <summary>备选方案标签（如「低槽位浪费」）；旧存档为空。</summary>
    public string AltTag { get; set; } = "";
    public bool FullyMet { get; set; }
    public string Meta { get; set; } = "";
    public string Charm { get; set; } = "";
    /// <summary>武器名（新存档记录；旧存档为空）。</summary>
    public string Weapon { get; set; } = "";
    /// <summary>护石本名（新存档记录；旧存档为空，可从 Charm 里解析）。</summary>
    public string CharmName { get; set; } = "";
    public List<SavedPiece> Pieces { get; set; } = new();
    public List<SavedDeco> Decos { get; set; } = new();
    /// <summary>技能状态行快照（新存档记录；旧存档为空，用旧徽章回退展示）。</summary>
    public List<SavedSkill> SkillSnapshots { get; set; } = new();
    public List<SavedPill> GearPills { get; set; } = new();
    public List<SavedPill> DecoPills { get; set; } = new();
    public List<SavedPill> MissPills { get; set; } = new();
    public List<SavedPill> ExtraPills { get; set; } = new();
    public string Bonus { get; set; } = "";
    public string Slot { get; set; } = "";
    public string EmptySlot { get; set; } = "";
    public string Source { get; set; } = "";
    /// <summary>上限解锁（极意）说明；旧存档为空。</summary>
    public string Cap { get; set; } = "";
    [JsonIgnore] public bool HasCap => !string.IsNullOrEmpty(Cap);

    [JsonIgnore] public string SubText => $"{SavedText} · {Meta}" + (Decos.Count > 0 ? $" · 珠子 {Decos.Count} 颗" : "");
    public override string ToString() => Name;
}

/// <summary>落盘的整体结构。</summary>
public sealed class LoadoutStoreData
{
    public int Version { get; set; } = 1;
    public List<LoadoutPreset> Presets { get; set; } = new();
    public List<SavedBuild> Builds { get; set; } = new();
}

/// <summary>读写 loadouts.json。坏文件不抛异常，退化成空配置。</summary>
public static class LoadoutStore
{
    static readonly JsonSerializerOptions JsonOpt = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>程序目录下的 loadouts.json（不放系统位置，配置文件跟程序同进同出）</summary>
    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "loadouts.json");

    public static LoadoutStoreData Load()
    {
        try
        {
            string path = FilePath;
            if (!File.Exists(path)) return new LoadoutStoreData();
            string text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return new LoadoutStoreData();
            var data = JsonSerializer.Deserialize<LoadoutStoreData>(text, JsonOpt);
            if (data == null) return new LoadoutStoreData();
            data.Presets ??= new List<LoadoutPreset>();
            data.Builds ??= new List<SavedBuild>();
            return data;
        }
        catch
        {
            // 文件被手改坏 / 没权限：当作空配置，别让整页打不开
            return new LoadoutStoreData();
        }
    }

    /// <summary>写盘，返回错误说明（null = 成功）。</summary>
    public static string? Save(LoadoutStoreData data)
    {
        try
        {
            string path = FilePath;
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            // 先写临时文件再替换，避免写到一半断电把配置整个毁掉
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(data, JsonOpt));
            File.Move(tmp, path, overwrite: true);
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return "程序目录不可写 —— 把整个程序文件夹挪到有写权限的位置（别放 Program Files 里）就能存了";
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}
