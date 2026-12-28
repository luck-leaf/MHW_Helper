using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace MhwSave.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // 必须在任何窗口创建前设置，否则对已创建的 HWND 目标无效
        bool software = RenderModeConfig.WantsSoftware(e.Args);
        RenderOptions.ProcessRenderMode = software ? RenderMode.SoftwareOnly : RenderMode.Default;

        base.OnStartup(e);
    }
}
