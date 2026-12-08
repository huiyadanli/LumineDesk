using System.Runtime.InteropServices;

namespace LumineDesk.Platform.Windows.Native;

/// <summary>dwmapi.dll。</summary>
internal static partial class DwmApi
{
    /// <summary>DWMWA_EXTENDED_FRAME_BOUNDS：窗口可见部分（不含阴影）的屏幕矩形，始终为物理像素。</summary>
    public const uint ExtendedFrameBounds = 9;

    /// <summary>DWMWA_CLOAKED：窗口是否被隐藏（如其他虚拟桌面上的 UWP 窗口）。</summary>
    public const uint Cloaked = 14;

    /// <summary>读取窗口属性。</summary>
    [LibraryImport("dwmapi.dll")]
    public static unsafe partial int DwmGetWindowAttribute(nint window, uint attribute, void* value, int size);
}
