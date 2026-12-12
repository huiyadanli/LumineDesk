using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using Microsoft.Extensions.Logging;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>按截图方式创建截图器。</summary>
public static class CaptureSourceFactory
{
    /// <summary>创建并启动截图器。</summary>
    public static CaptureSource Create(CaptureMode mode, nint window, IClock clock, ILoggerFactory loggerFactory)
    {
        return mode switch
        {
            CaptureMode.Wgc => new WgcCaptureSource(window, false, clock, loggerFactory.CreateLogger<WgcCaptureSource>()),
            CaptureMode.WgcHdr => new WgcCaptureSource(window, true, clock, loggerFactory.CreateLogger<WgcCaptureSource>()),
            CaptureMode.BitBlt => new BitBltCaptureSource(window, clock, loggerFactory.CreateLogger<BitBltCaptureSource>()),
            CaptureMode.DwmSharedSurface => new DwmSharedSurfaceCaptureSource(window, clock,
                loggerFactory.CreateLogger<DwmSharedSurfaceCaptureSource>()),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown capture mode"),
        };
    }
}
