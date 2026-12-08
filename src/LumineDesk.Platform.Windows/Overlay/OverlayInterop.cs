using LumineDesk.Platform.Windows.Native;
using LumineDesk.Platform.Windows.Window;

namespace LumineDesk.Platform.Windows.Overlay;

/// <summary>
/// 遮罩窗口需要的 Win32 操作。只提供机制，位置和显示与否由应用层决定。
/// </summary>
public static class OverlayInterop
{
    /// <summary>
    /// 把窗口设为遮罩：点击穿透、不抢焦点、不出现在任务栏和 Alt+Tab，并排除在所有截图之外。
    /// 必须在窗口第一次显示之前调用。
    /// </summary>
    /// <param name="overlay">遮罩窗口句柄。</param>
    /// <returns>是否成功排除截图（失败时遮罩可能进入 BitBlt 以外方式的截图）。</returns>
    public static bool Configure(nint overlay)
    {
        var style = User32.GetWindowLongPtr(overlay, User32.GwlExStyle);
        style |= (nint)(User32.WsExTransparent | User32.WsExLayered | User32.WsExNoActivate | User32.WsExToolWindow);
        User32.SetWindowLongPtr(overlay, User32.GwlExStyle, style);
        return User32.SetWindowDisplayAffinity(overlay, User32.WdaExcludeFromCapture);
    }

    /// <summary>读取游戏窗口的客户区和前台状态；窗口已关闭或最小化时返回 null。</summary>
    public static GameWindowAnchor? Query(nint game)
    {
        if (game == 0 || !User32.IsWindow(game) || User32.IsIconic(game)
            || !WindowGeometry.TryGetClientScreenRect(game, out var rect))
        {
            return null;
        }

        return new GameWindowAnchor(new ScreenRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top),
            User32.GetForegroundWindow() == game);
    }

    /// <summary>窗口的外框（物理像素）。</summary>
    public static ScreenRect? GetBounds(nint window)
    {
        return User32.GetWindowRect(window, out var rect)
            ? new ScreenRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top)
            : null;
    }

    /// <summary>虚拟桌面（所有显示器）的范围。</summary>
    public static ScreenRect VirtualScreen() => new(
        User32.GetSystemMetrics(User32.SmXVirtualScreen), User32.GetSystemMetrics(User32.SmXVirtualScreen + 1),
        User32.GetSystemMetrics(User32.SmXVirtualScreen + 2), User32.GetSystemMetrics(User32.SmXVirtualScreen + 3));

    /// <summary>移动遮罩并设置是否置顶，不改变大小、不激活。</summary>
    public static void Place(nint overlay, int x, int y, bool topmost)
    {
        User32.SetWindowPos(overlay, topmost ? User32.HwndTopmost : User32.HwndNoTopmost, x, y, 0, 0,
            User32.SwpNoSize | User32.SwpNoActivate | User32.SwpNoOwnerZOrder);
    }
}
