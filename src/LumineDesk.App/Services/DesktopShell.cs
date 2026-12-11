using System.Windows;
using System.Windows.Interop;
using LumineDesk.Platform.Windows.Window;

namespace LumineDesk.App.Services;

/// <summary>
/// 界面用到的桌面操作：切回游戏窗口、闪烁主窗口的任务栏按钮。ViewModel 通过它间接调用 Win32。
/// </summary>
public sealed class DesktopShell
{
    /// <summary>把游戏窗口切到前台（最小化时先还原）。</summary>
    /// <param name="window">窗口句柄。</param>
    /// <returns>是否已请求切换。</returns>
    public bool Activate(nint window) => DesktopWindows.Activate(window);

    /// <summary>闪烁主窗口的任务栏按钮，提醒用户会话已结束，不抢焦点。</summary>
    public void FlashMainWindow()
    {
        if (Application.Current?.MainWindow is { IsLoaded: true } main && !main.IsActive)
        {
            DesktopWindows.FlashTaskbar(new WindowInteropHelper(main).Handle);
        }
    }
}
