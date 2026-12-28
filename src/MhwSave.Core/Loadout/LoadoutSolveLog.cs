using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace MhwSave.Core.Loadout;

/// <summary>
/// 配装计算的详细日志：一次求解写一个文件，放在程序目录的 logs 下。
/// 所有写入都吞掉异常 —— 日志只用于排查，不能因为它写失败把配装计算搞崩。
/// </summary>
internal sealed class LoadoutSolveLog : IDisposable
{
    const int KeepFiles = 60;

    readonly StreamWriter? _writer;
    readonly object _gate = new();

    public string FilePath { get; }

    private LoadoutSolveLog(string path, StreamWriter writer)
    {
        FilePath = path;
        _writer = writer;
    }

    public static LoadoutSolveLog? TryCreate(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return null;
        try
        {
            Directory.CreateDirectory(directory);
            PruneOld(directory);

            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            string path = Path.Combine(directory, $"loadout_{stamp}.log");
            for (int i = 2; i < 1000 && File.Exists(path); i++)
                path = Path.Combine(directory, $"loadout_{stamp}_{i}.log");

            var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            var writer = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = true };
            var log = new LoadoutSolveLog(path, writer);
            log.WriteHeader();
            return log;
        }
        catch
        {
            return null;
        }
    }

    static void PruneOld(string directory)
    {
        try
        {
            var files = new DirectoryInfo(directory)
                .GetFiles("loadout_*.log")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Skip(KeepFiles - 1)
                .ToList();
            foreach (var f in files)
            {
                try { f.Delete(); } catch { }
            }
        }
        catch { }
    }

    void WriteHeader()
    {
        string version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString()
                         ?? typeof(LoadoutSolveLog).Assembly.GetName().Version?.ToString()
                         ?? "?";
        Line("================================================================================");
        Line("MHW_Helper 配装计算详细日志");
        Kv("生成时间", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz"));
        Kv("程序版本", version);
        Kv("运行环境", $"{RuntimeInformation.FrameworkDescription} / {RuntimeInformation.OSDescription}");
        Kv("日志文件", FilePath);
        Line("================================================================================");
    }

    public void Line(string text = "")
    {
        if (_writer == null) return;
        lock (_gate)
        {
            try { _writer.WriteLine(text); } catch { }
        }
    }

    public void Section(string title)
    {
        Line();
        Line($"── {title} ──");
    }

    public void Kv(string key, object? value)
    {
        Line($"  {key}: {value ?? "(null)"}");
    }

    /// <summary>写一组条目，每行一个；条目已经由调用方格式化好。</summary>
    public void Items(string title, System.Collections.Generic.IEnumerable<string> items, string emptyText = "(无)")
    {
        Line($"  {title}:");
        bool any = false;
        foreach (var item in items)
        {
            any = true;
            Line("    " + item);
        }
        if (!any) Line("    " + emptyText);
    }

    public void Dispose()
    {
        if (_writer == null) return;
        lock (_gate)
        {
            try { _writer.Flush(); _writer.Dispose(); } catch { }
        }
    }
}