using System.Runtime.InteropServices;

namespace LumineDesk.Platform.Windows.Native;

/// <summary>gdi32.dll。</summary>
internal static partial class Gdi32
{
    /// <summary>SRCCOPY。</summary>
    public const uint SrcCopy = 0x00CC0020;

    /// <summary>CAPTUREBLT：同时截取分层窗口。</summary>
    public const uint CaptureBlt = 0x40000000;

    /// <summary>创建兼容 DC。</summary>
    [LibraryImport("gdi32.dll")]
    public static partial nint CreateCompatibleDC(nint dc);

    /// <summary>删除 DC。</summary>
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteDC(nint dc);

    /// <summary>创建 DIB 位图，像素内存由系统分配。</summary>
    [LibraryImport("gdi32.dll")]
    public static unsafe partial nint CreateDIBSection(nint dc, BitmapInfoHeader* info, uint usage, out nint bits, nint section, uint offset);

    /// <summary>把对象选入 DC。</summary>
    [LibraryImport("gdi32.dll")]
    public static partial nint SelectObject(nint dc, nint gdiObject);

    /// <summary>删除 GDI 对象。</summary>
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteObject(nint gdiObject);

    /// <summary>读取 GDI 对象信息。</summary>
    [LibraryImport("gdi32.dll", EntryPoint = "GetObjectW")]
    public static unsafe partial int GetObject(nint gdiObject, int size, void* buffer);

    /// <summary>位块传输。</summary>
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool BitBlt(nint destination, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint rop);

    /// <summary>等待 GDI 批处理完成。</summary>
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GdiFlush();
}
