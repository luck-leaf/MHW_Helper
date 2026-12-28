using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MhwSave.App.ViewModels;

/// <summary>程序级设置（跟程序目录走，整个文件夹拷走就带走设置）。</summary>
public sealed class AppSettingsData
{
    /// <summary>配装计算是否写详细排查日志；默认开启。</summary>
    public bool DetailedLogEnabled { get; set; } = true;
}

/// <summary>
/// 读写程序目录下的 settings.json。文件缺失 / 损坏时都按默认值兜底（详细日志开启），
/// 不让设置读取失败拖垮启动。
/// </summary>
public static class AppSettingsStore
{
    static readonly JsonSerializerOptions JsonOpt = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    static AppSettingsData? _cache;

    /// <summary>程序目录下的 settings.json。</summary>
    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "settings.json");

    /// <summary>配装详细日志目录（程序目录下的 logs）。</summary>
    public static string LogDirectory => Path.Combine(AppContext.BaseDirectory, "logs");

    public static bool DetailedLogEnabled
    {
        get => Current.DetailedLogEnabled;
        set
        {
            var data = Current;
            if (data.DetailedLogEnabled == value) return;
            data.DetailedLogEnabled = value;
            Save(data);
        }
    }

    static AppSettingsData Current => _cache ??= Load();

    static AppSettingsData Load()
    {
        try
        {
            string path = FilePath;
            if (!File.Exists(path)) return new AppSettingsData();
            string text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return new AppSettingsData();
            return JsonSerializer.Deserialize<AppSettingsData>(text, JsonOpt) ?? new AppSettingsData();
        }
        catch
        {
            return new AppSettingsData();
        }
    }

    static void Save(AppSettingsData data)
    {
        try
        {
            string path = FilePath;
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(data, JsonOpt));
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            // 设置写失败不影响当前会话（内存里的值已经生效），下次启动仍按旧文件
        }
    }
}