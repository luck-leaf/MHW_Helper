using System;
using System.IO;
using System.Linq;

namespace MhwSave.App;

/// <summary>
/// WPF 渲染模式开关。
/// WPF 通过 D3D9Ex 绘制到 DWM 合成表面：混合显卡切换、分辨率/刷新率模式变更、
/// 虚拟显示适配器插拔都会导致 D3D9 设备丢失，严重时 wpfgfx_v0400.dll 崩溃。
/// 强制 SoftwareOnly 可完全绕开 D3D9，代价是没有硬件加速（本工具是静态信息界面，无感）。
/// </summary>
public static class RenderModeConfig
{
    private static string ConfigPath =>
        Path.Combine(AppContext.BaseDirectory, "render.config");

    /// <summary>命令行 --soft / --hard 优先，其次是 exe 旁的 render.config。</summary>
    public static bool WantsSoftware(string[] args)
    {
        if (args.Any(a => a.Equals("--soft", StringComparison.OrdinalIgnoreCase))) return true;
        if (args.Any(a => a.Equals("--hard", StringComparison.OrdinalIgnoreCase))) return false;

        try
        {
            if (File.Exists(ConfigPath))
                return File.ReadAllText(ConfigPath).Trim().Equals("software", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            // 读不到就当默认为硬件渲染
        }
        return false;
    }

    public static void Set(bool software)
    {
        try
        {
            File.WriteAllText(ConfigPath, software ? "software" : "hardware");
        }
        catch
        {
            // 无视写入失败
        }
    }

    public static bool IsSoftware =>
        System.Windows.Media.RenderOptions.ProcessRenderMode == System.Windows.Interop.RenderMode.SoftwareOnly;

    /// <summary>当前渲染档位描述，直接显示在界面上。</summary>
    public static string Describe()
    {
        int tier = System.Windows.Media.RenderCapability.Tier >> 16;
        string tierText = tier switch
        {
            0 => "Tier 0 · 无硬件加速",
            1 => "Tier 1 · 部分硬件加速",
            2 => "Tier 2 · 完整硬件加速",
            _ => $"Tier {tier}",
        };

        return IsSoftware
            ? $"软件渲染（已绕开 D3D9，{tierText}）"
            : $"硬件渲染 D3D9Ex（{tierText}）";
    }
}
