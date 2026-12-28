using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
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
    private static readonly Lazy<ZipArchive?> MonsterZip = new(OpenMonsterZip);
    private static readonly Dictionary<(string Kind, string Name), BitmapSource?> Cache = new();
    private static readonly Dictionary<string, BitmapSource?> MonsterCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();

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
                var zip = MonsterZip.Value;
                var entry = zip?.GetEntry(em + ".png");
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

    private static BitmapSource? LoadPng(string file)
    {
        var zip = Zip.Value;
        if (zip == null) return null;
        var entry = zip.GetEntry(file);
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
}