using System.Runtime.InteropServices;
using LumineDesk.Platform.Windows.Native;

namespace LumineDesk.Platform.Windows.Window;

/// <summary>
/// 界面需要的窗口操作：切到指定窗口、闪烁任务栏按钮。只提供机制，何时调用由应用层决定。
/// </summary>
public static class DesktopWindows
{
    /// <summary>
    /// 把窗口切到前台：最小化时先还原。只有本进程在前台（例如用户刚点了按钮）时 Windows 才允许切换。
    /// </summary>
    /// <param name="window">窗口句柄。</param>
    /// <returns>窗口存在并已请求切换时为 true。</returns>
    public static bool Activate(nint window)
    {
        if (window == 0 || !User32.IsWindow(window))
        {
            return false;
        }

        if (User32.IsIconic(window))
        {
            User32.ShowWindow(window, User32.SwRestore);
        }

        return User32.SetForegroundWindow(window);
    }

    /// <summary>闪烁窗口的任务栏按钮直到它回到前台，不抢焦点。</summary>
    /// <param name="window">窗口句柄。</param>
    public static void FlashTaskbar(nint window)
    {
        if (window == 0)
        {
            return;
        }

        var info = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(),
            Window = window,
            Flags = User32.FlashTray | User32.FlashTimerNoForeground,
        };
        User32.FlashWindowEx(in info);
    }
}
