using LumineDesk.Platform.Windows.Native;

namespace LumineDesk.Platform.Windows.Window;

/// <summary>
/// 窗口几何信息。进程使用 PerMonitorV2 时，这些坐标都是物理像素。
/// </summary>
internal static class WindowGeometry
{
    /// <summary>要求的客户区宽度。</summary>
    public const int RequiredWidth = 1920;

    /// <summary>要求的客户区高度。</summary>
    public const int RequiredHeight = 1080;

    /// <summary>DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2。</summary>
    public const nint PerMonitorAwareV2 = -4;

    /// <summary>
    /// 客户区在屏幕上的矩形。窗口不存在或已最小化时返回 false。
    /// </summary>
    public static bool TryGetClientScreenRect(nint window, out Rect rect)
    {
        rect = default;
        if (!User32.GetClientRect(window, out var client))
        {
            return false;
        }

        var origin = new Point();
        if (!User32.ClientToScreen(window, ref origin))
        {
            return false;
        }

        rect = new Rect(origin.X, origin.Y, origin.X + client.Width, origin.Y + client.Height);
        return true;
    }

    /// <summary>窗口可见部分（不含阴影）的屏幕矩形，即 WGC 截到的范围。</summary>
    public static unsafe bool TryGetFrameBounds(nint window, out Rect rect)
    {
        Rect bounds;
        var result = DwmApi.DwmGetWindowAttribute(window, DwmApi.ExtendedFrameBounds, &bounds, sizeof(Rect));
        rect = bounds;
        return result == 0;
    }

    /// <summary>
    /// 检查客户区是否严格为 1920×1080，不符合时返回错误说明（含实际尺寸和 DPI）。最小化的窗口不检查。
    /// </summary>
    public static string? CheckClientSize(nint window)
    {
        if (User32.IsIconic(window))
        {
            return null;
        }

        if (!TryGetClientScreenRect(window, out var rect))
        {
            return "Cannot read the game window client area";
        }

        if (rect.Width == RequiredWidth && rect.Height == RequiredHeight)
        {
            return null;
        }

        return $"The game window client area is {rect.Width}x{rect.Height} physical pixels (DPI {User32.GetDpiForWindow(window)}); "
               + $"set the game to a {RequiredWidth}x{RequiredHeight} window";
    }

    /// <summary>窗口是否不感知 DPI（被系统拉伸显示）。</summary>
    public static bool IsDpiUnaware(nint window)
    {
        var context = User32.GetWindowDpiAwarenessContext(window);
        return context != 0 && User32.GetAwarenessFromDpiAwarenessContext(context) == 0;
    }

    /// <summary>窗口标题。</summary>
    public static unsafe string GetTitle(nint window)
    {
        var length = User32.GetWindowTextLength(window);
        if (length <= 0)
        {
            return string.Empty;
        }

        var buffer = stackalloc char[length + 1];
        var copied = User32.GetWindowText(window, buffer, length + 1);
        return new string(buffer, 0, copied);
    }

    /// <summary>窗口类名。</summary>
    public static unsafe string GetClassName(nint window)
    {
        var buffer = stackalloc char[256];
        var copied = User32.GetClassName(window, buffer, 256);
        return copied > 0 ? new string(buffer, 0, copied) : string.Empty;
    }

    /// <summary>
    /// 在 PerMonitorV2 上下文中执行，保证读到的坐标是物理像素（与进程清单的设置无关）。
    /// </summary>
    public static T InPhysicalPixels<T>(Func<T> action)
    {
        var previous = User32.SetThreadDpiAwarenessContext(PerMonitorAwareV2);
        try
        {
            return action();
        }
        finally
        {
            if (previous != 0)
            {
                User32.SetThreadDpiAwarenessContext(previous);
            }
        }
    }
}
