using System.Runtime.InteropServices;
using LumineDesk.Platform.Windows.Native;
using Windows.Graphics.Capture;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// 为窗口创建 WGC 的 GraphicsCaptureItem（经 IGraphicsCaptureItemInterop）。
/// </summary>
internal static class GraphicsCaptureItems
{
    /// <summary>运行时类名。</summary>
    private const string ClassName = "Windows.Graphics.Capture.GraphicsCaptureItem";

    /// <summary>保证进程中存在 MTA，未初始化 COM 的线程也能调用 WinRT。</summary>
    private static readonly Lazy<nint> MtaCookie = new(() =>
    {
        Marshal.ThrowExceptionForHR(WinRtInterop.CoIncrementMTAUsage(out var cookie));
        return cookie;
    });

    /// <summary>为窗口创建截图项。</summary>
    /// <exception cref="COMException">窗口不支持 WGC（如受保护的窗口）。</exception>
    public static unsafe GraphicsCaptureItem CreateForWindow(nint window)
    {
        _ = MtaCookie.Value;
        Marshal.ThrowExceptionForHR(WinRtInterop.WindowsCreateString(ClassName, ClassName.Length, out var className));
        nint interop;
        try
        {
            Marshal.ThrowExceptionForHR(WinRtInterop.RoGetActivationFactory(className, WinRtInterop.GraphicsCaptureItemInteropId,
                out interop));
        }
        finally
        {
            WinRtInterop.WindowsDeleteString(className);
        }

        nint item;
        try
        {
            // IGraphicsCaptureItemInterop::CreateForWindow 是 IUnknown 之后的第一个方法。
            var createForWindow = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)(*(nint**)interop)[3];
            var itemId = WinRtInterop.GraphicsCaptureItemId;
            Marshal.ThrowExceptionForHR(createForWindow(interop, window, &itemId, &item));
        }
        finally
        {
            Marshal.Release(interop);
        }

        try
        {
            return GraphicsCaptureItem.FromAbi(item);
        }
        finally
        {
            Marshal.Release(item);
        }
    }

}
