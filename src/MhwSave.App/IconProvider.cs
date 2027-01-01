using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace MhwSave.App;

/// <summary>
/// 物品 / 装备图标：从 MhwSave.Core 内嵌的 iconmap.json（名称 → 文件名）+ icons.zip 里取图。
/// 按需解码并缓存，查不到返回 null（界面上留空位即可）。
/// - 武器 / 防具 / 套装：MHW 装备栏字形图标（按稀有度着色，来源 github.com/OthelloRhin/MHW_Icons_SVG，MIT），
///   由 tools/GlyphIconGen 栅格化 + tools/build_glyph_icons.ps1 打包；
/// - 护石 / 珠子 / 素材：kiranico 的小图标，由 tools/build_icons.ps1 抓取打包。
/// </summary>
public static class IconProvider
{
    private static readonly Lazy<Dictionary<string, Dictionary<string, string>>> Map = new(LoadMap);
    private static readonly Lazy<ZipArchive?> Zip = new(OpenZip);
    private static readonly Lazy<ZipArchive?> SharpZip = new(OpenSharpZip);
    private static readonly Lazy<ZipArchive?> ExtraZip = new(OpenExtraZip);
    private static readonly Lazy<ZipArchive?> MonsterZip = new(OpenMonsterZip);
    private static readonly Lazy<ZipArchive?> SharpMonsterZip = new(OpenSharpMonsterZip);
    private static readonly Lazy<Dictionary<string, string>> MonsterEmMap = new(LoadMonsterEm);
    private static readonly Dictionary<(string Kind, string Name), BitmapSource?> Cache = new();
    private static readonly Dictionary<string, BitmapSource?> MonsterCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, Lazy<Task<BitmapSource?>>> AsyncCache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, BitmapSource?> ReadyCache = new(StringComparer.Ordinal);
    private static readonly object Gate = new();

    // ═════════ 列表/卡片用：可延迟、后台解码的图标键 ═════════
    // 视图模型只存字符串键，控件先把空位布局出来，再由 AsyncIcon 在后台调用 IconProvider.Resolve
    // 解码并通过 Freeze 的 BitmapImage 回填到 UI 线程；避免控件模板初始化时在 UI 线程同步解图。

    public static string Key(string kind, string? name)
        => string.IsNullOrEmpty(name) ? "" : kind + "|" + name;

    public static string MonsterKey(string? em)
        => string.IsNullOrEmpty(em) ? "" : "@monster|" + em;

    public static string SlotKey(int level)
        => level is >= 1 and <= 4 ? "@slot|" + level : "";

    public static string SkillKey(string? skillName)
        => string.IsNullOrEmpty(skillName) ? "" : "@skill|" + skillName;

    public static string SetBonusKey() => "@bonus|";

    public static string ElementKey(string? element)
    {
        if (string.IsNullOrEmpty(element)) return "";
        string key = element.Trim().ToLowerInvariant();
        return key == "none" ? "" : "@element|" + key;
    }

    public static string CraftKey() => "@craft|";

    /// <summary>图标键是否已经解析过（包括解析为 null 的缺失图标），供 UI 线程直接复用已冻结位图。</summary>
    public static bool TryGetLoaded(string? key, out BitmapSource? bitmap)
    {
        if (string.IsNullOrEmpty(key))
        {
            bitmap = null;
            return true;
        }
        return ReadyCache.TryGetValue(key, out bitmap);
    }

    /// <summary>把图标键解析成冻结的位图；只在后台线程调用（AsyncIcon 负责调度）。</summary>
    public static BitmapSource? Resolve(string? key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        if (ReadyCache.TryGetValue(key, out var cached)) return cached;
        int bar = key.IndexOf('|');
        if (bar <= 0) return null;
        string kind = key[..bar];
        string name = key[(bar + 1)..];
        BitmapSource? bmp = kind switch
        {
            "@monster" => GetMonsterIcon(name),
            "@slot" => int.TryParse(name, out int lv) ? SlotIcon(lv) : null,
            "@skill" => SkillIcon(name),
            "@bonus" => SetBonusIcon(),
            "@element" => ElementIcon(name),
            "@craft" => CraftMarkIcon(),
            _ => Get(kind, name),
        };
        ReadyCache[key] = bmp;
        return bmp;
    }

    /// <summary>同一个图标键只解码一次；调用方 await 后会回到自己的调度线程再使用位图。</summary>
    public static Task<BitmapSource?> LoadAsync(string? key)
    {
        if (string.IsNullOrEmpty(key)) return Task.FromResult<BitmapSource?>(null);
        if (ReadyCache.TryGetValue(key, out var ready)) return Task.FromResult(ready);
        return AsyncCache.GetOrAdd(key, k =>
            new Lazy<Task<BitmapSource?>>(() => Task.Run(() => Resolve(k)))).Value;
    }

    /// <summary>怪物中文名 → em 编号（Data\monster_em.json，取自 mhdatalab 的 monster_index.json）。</summary>
    public static string? MonsterEmByName(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        return MonsterEmMap.Value.TryGetValue(name, out var em) ? em : null;
    }

    private static Dictionary<string, string> LoadMonsterEm()
    {
        try
        {
            using var s = typeof(MhwSave.Core.MhwDatabase).Assembly
                .GetManifestResourceStream("MhwSave.Core.Data.monster_em.json");
            if (s == null) return new Dictionary<string, string>(StringComparer.Ordinal);
            using var doc = JsonDocument.Parse(s);
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in doc.RootElement.EnumerateObject())
                if (kv.Value.ValueKind == JsonValueKind.String) map[kv.Name] = kv.Value.GetString() ?? "";
            return map;
        }
        catch { return new Dictionary<string, string>(StringComparer.Ordinal); }
    }

    private static ZipArchive? OpenSharpMonsterZip()
    {
        var s = typeof(MhwSave.Core.MhwDatabase).Assembly
            .GetManifestResourceStream("MhwSave.Core.Data.sharp_monster_icons.zip");
        if (s == null) return null;
        try { return new ZipArchive(s, ZipArchiveMode.Read, leaveOpen: true); }
        catch { return null; }
    }

    /// <summary>怪物头像：MhwSave.Core 内嵌的 monster_icons.zip，条目名 emXXX_YY.png（取自 HunterPie 资源）。</summary>
    public static BitmapSource? GetMonsterIcon(string? em)
    {
        if (string.IsNullOrEmpty(em)) return null;
        lock (Gate)
        {
            if (MonsterCache.TryGetValue(em, out var hit)) return hit;
            BitmapSource? bmp = null;
            try
            {
                bmp = LoadFromZip(SharpMonsterZip.Value, em + ".png") ?? LoadFromZip(MonsterZip.Value, em + ".png");
            }
            catch
            {
                bmp = null;
            }
            MonsterCache[em] = bmp;
            return bmp;
        }
    }

    private static ZipArchive? OpenMonsterZip()
    {
        var s = typeof(MhwSave.Core.MhwDatabase).Assembly
            .GetManifestResourceStream("MhwSave.Core.Data.monster_icons.zip");
        if (s == null) return null;
        try { return new ZipArchive(s, ZipArchiveMode.Read, leaveOpen: true); }
        catch { return null; }
    }

    // ═════════ UI 小图标（孔位槽 / 技能六边形 / 套装技能） ═════════

    private static readonly Lazy<ZipArchive?> UiZip = new(OpenUiZip);
    private static readonly Lazy<ZipArchive?> SharpUiZip = new(OpenSharpUiZip);
    private static readonly Lazy<Dictionary<string, int>> SkillColors = new(LoadSkillColors);
    private static readonly Dictionary<string, BitmapSource?> UiCache = new(StringComparer.Ordinal);

    /// <summary>镶嵌槽图标：1~4 级（游戏原版解包图，64×64 带 alpha）。</summary>
    public static BitmapSource? SlotIcon(int level) =>
        level < 1 || level > 4 ? null : GetUi("slot" + level + ".png");

    /// <summary>技能图标：游戏里同一枚六边形，按技能配色区分（ui_icons.zip 的 skcNN.png）。</summary>
    public static BitmapSource? SkillIcon(string? skillName)
    {
        if (string.IsNullOrEmpty(skillName)) return null;
        var colors = SkillColors.Value;
        var col = colors.TryGetValue(skillName, out var c) ? c : 0;
        return GetUi("skc" + col + ".png");
    }

    /// <summary>技能图标：先按技能名查配色；查不到（例如传入的是套装技能 slug）就给中性灰六边形。</summary>
    public static BitmapSource? SkillIconOrBonus(string? key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        return SkillColors.Value.TryGetValue(key, out var c) ? GetUi("skc" + c + ".png") : GetUi("setbonus.png");
    }

    /// <summary>套装技能图标（中性灰六边形）。</summary>
    public static BitmapSource? SetBonusIcon() => GetUi("setbonus.png");

    private static BitmapSource? GetUi(string file)
    {
        lock (Gate)
        {
            if (UiCache.TryGetValue(file, out var hit)) return hit;
            BitmapSource? bmp = null;
            try
            {
                bmp = LoadFromZip(SharpUiZip.Value, file) ?? LoadFromZip(UiZip.Value, file);
            }
            catch { bmp = null; }
            UiCache[file] = bmp;
            return bmp;
        }
    }

    /// <summary>锐化 + 去半透明的同名覆盖包（Data\sharp_ui.zip，取自 mhdatalab 解包图重采样）。</summary>
    private static ZipArchive? OpenSharpUiZip()
    {
        var s = typeof(MhwSave.Core.MhwDatabase).Assembly
            .GetManifestResourceStream("MhwSave.Core.Data.sharp_ui.zip");
        if (s == null) return null;
        try { return new ZipArchive(s, ZipArchiveMode.Read, leaveOpen: true); }
        catch { return null; }
    }

    private static ZipArchive? OpenUiZip()
    {
        var s = typeof(MhwSave.Core.MhwDatabase).Assembly
            .GetManifestResourceStream("MhwSave.Core.Data.ui_icons.zip");
        if (s == null) return null;
        try { return new ZipArchive(s, ZipArchiveMode.Read, leaveOpen: true); }
        catch { return null; }
    }

    // ═════════ 武器派生树节点的角标（属性图标 / 可制作锤子） ═════════

    private static readonly Lazy<ZipArchive?> MarkZip = new(OpenMarkZip);
    private static readonly Dictionary<string, BitmapSource?> MarkCache = new(StringComparer.Ordinal);

    /// <summary>武器属性图标：water / fire / thunder / ice / dragon / poison / sleep / paralysis / blast / stun。</summary>
    public static BitmapSource? ElementIcon(string? element)
    {
        if (string.IsNullOrEmpty(element)) return null;
        var key = element.Trim().ToLowerInvariant();
        if (key == "none") return null;
        return GetMark("el-" + key + ".png");
    }

    /// <summary>可制作标记：原版紫底银锤（能直接用素材打造的武器才挂，升级获得的没有）。</summary>
    public static BitmapSource? CraftMarkIcon() => GetMark("craftable.png");

    private static BitmapSource? GetMark(string file)
    {
        lock (Gate)
        {
            if (MarkCache.TryGetValue(file, out var hit)) return hit;
            BitmapSource? bmp = null;
            try
            {
                var entry = MarkZip.Value?.GetEntry(file);
                if (entry != null)
                {
                    using var es = entry.Open();
                    var ms = new MemoryStream();
                    es.CopyTo(ms);
                    ms.Position = 0;
                    var img = new BitmapImage();
                    img.BeginInit();
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.StreamSource = ms;
                    img.EndInit();
                    img.Freeze();
                    bmp = img;
                }
            }
            catch { bmp = null; }
            MarkCache[file] = bmp;
            return bmp;
        }
    }

    private static ZipArchive? OpenMarkZip()
    {
        var s = typeof(MhwSave.Core.MhwDatabase).Assembly
            .GetManifestResourceStream("MhwSave.Core.Data.weapon_marks.zip");
        if (s == null) return null;
        try { return new ZipArchive(s, ZipArchiveMode.Read, leaveOpen: true); }
        catch { return null; }
    }

    private static Dictionary<string, int> LoadSkillColors()
    {
        using var s = typeof(MhwSave.Core.MhwDatabase).Assembly
            .GetManifestResourceStream("MhwSave.Core.Data.skill_colors.json");
        if (s == null) return new Dictionary<string, int>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(s);
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var kv in doc.RootElement.EnumerateObject())
            if (kv.Value.TryGetInt32(out var c)) map[kv.Name] = c;
        return map;
    }

    /// <summary>kind：weapons / armors / charms / decos / items；name 为库里的中文名称。</summary>
    public static BitmapSource? Get(string kind, string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        var key = (kind, name);
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var hit)) return hit;
            BitmapSource? bmp = null;
            try
            {
                if (Map.Value.TryGetValue(kind, out var m) && m.TryGetValue(name, out var file))
                    bmp = LoadPng(file);
            }
            catch
            {
                bmp = null;
            }
            Cache[key] = bmp;
            return bmp;
        }
    }

    private static Dictionary<string, Dictionary<string, string>> LoadMap()
    {
        using var s = typeof(MhwSave.Core.MhwDatabase).Assembly
            .GetManifestResourceStream("MhwSave.Core.Data.iconmap.json");
        if (s == null) return new Dictionary<string, Dictionary<string, string>>();
        using var doc = JsonDocument.Parse(s);
        var map = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var kind in doc.RootElement.EnumerateObject())
        {
            var inner = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in kind.Value.EnumerateObject()) inner[kv.Name] = kv.Value.GetString() ?? "";
            map[kind.Name] = inner;
        }

        // 补充映射（Data\iconmap_extra.json）：后补的零散图标，覆盖前面的同名项
        using var es = typeof(MhwSave.Core.MhwDatabase).Assembly
            .GetManifestResourceStream("MhwSave.Core.Data.iconmap_extra.json");
        if (es != null)
        {
            using var doc2 = JsonDocument.Parse(es);
            foreach (var kind in doc2.RootElement.EnumerateObject())
            {
                if (!map.TryGetValue(kind.Name, out var inner))
                    map[kind.Name] = inner = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var kv in kind.Value.EnumerateObject()) inner[kv.Name] = kv.Value.GetString() ?? "";
            }
        }
        return map;
    }

    private static ZipArchive? OpenZip()
    {
        var s = typeof(MhwSave.Core.MhwDatabase).Assembly
            .GetManifestResourceStream("MhwSave.Core.Data.icons.zip");
        if (s == null) return null;
        try { return new ZipArchive(s, ZipArchiveMode.Read, leaveOpen: true); }
        catch { return null; }
    }

    /// <summary>锐化 + 提饱和的同名覆盖包（Data\sharp_icons.zip）：护石换成 mhdatalab 的护石剪影，珠子/素材去半透明。</summary>
    private static ZipArchive? OpenSharpZip()
    {
        var s = typeof(MhwSave.Core.MhwDatabase).Assembly
            .GetManifestResourceStream("MhwSave.Core.Data.sharp_icons.zip");
        if (s == null) return null;
        try { return new ZipArchive(s, ZipArchiveMode.Read, leaveOpen: true); }
        catch { return null; }
    }

    /// <summary>补充图标包（Data\sharp_items_extra.zip）：零散缺图的素材。</summary>
    private static ZipArchive? OpenExtraZip()
    {
        var s = typeof(MhwSave.Core.MhwDatabase).Assembly
            .GetManifestResourceStream("MhwSave.Core.Data.sharp_items_extra.zip");
        if (s == null) return null;
        try { return new ZipArchive(s, ZipArchiveMode.Read, leaveOpen: true); }
        catch { return null; }
    }

    private static BitmapSource? LoadFromZip(ZipArchive? zip, string file)
    {
        var entry = zip?.GetEntry(file);
        if (entry == null) return null;
        using var es = entry.Open();
        var ms = new MemoryStream();
        es.CopyTo(ms);
        ms.Position = 0;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private static BitmapSource? LoadPng(string file)
    {
        return LoadFromZip(SharpZip.Value, file)
            ?? LoadFromZip(ExtraZip.Value, file)
            ?? LoadFromZip(Zip.Value, file);
    }
}
