using LumineDesk.Core.Ports;
using LumineDesk.Platform.Windows.Native;
using LumineDesk.Platform.Windows.Window;
using Microsoft.Extensions.Logging;
using Vortice.Direct3D11;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// DwmGetDxSharedSurface 截图：打开 DWM 为窗口保存的共享纹理，在 GPU 上裁出客户区，回读一次并画上指针。
/// 窗口被遮挡时仍能截到。依赖未公开的 API。
/// </summary>
public sealed class DwmSharedSurfaceCaptureSource : PollingCaptureSource
{
    /// <summary>截图帧率。</summary>
    public const double FramesPerSecond = 60;

    /// <summary>指针叠加。</summary>
    private readonly CursorOverlay _cursor = new();

    /// <summary>D3D 设备，出错后重建。</summary>
    private ID3D11Device? _device;

    /// <summary>纹理读取器。</summary>
    private TextureReader? _reader;

    /// <summary>是否已提示过表面尺寸无法对应。</summary>
    private bool _geometryWarned;

    /// <summary>创建并启动截图。</summary>
    public DwmSharedSurfaceCaptureSource(nint window, IClock clock, ILogger<DwmSharedSurfaceCaptureSource> logger)
        : base(window, FramesPerSecond, clock, logger)
    {
        Start();
    }

    /// <inheritdoc />
    protected override bool CaptureOnce()
    {
        var captureStartedAt = Clock.Now;
        if (User32.IsIconic(Window) || !WindowGeometry.TryGetClientScreenRect(Window, out var client))
        {
            return false;
        }

        if (!User32.DwmGetDxSharedSurface(Window, out var handle, out _, out _, out _, out _) || handle == 0)
        {
            throw new InvalidOperationException("DwmGetDxSharedSurface returned no surface");
        }

        try
        {
            _device ??= D3D11Devices.CreateDevice();
            _reader ??= new TextureReader(_device);
            using var surface = _device.OpenSharedResource<ID3D11Texture2D>(handle);
            if (!TryLocateClient(surface, client, out var left, out var top))
            {
                return false;
            }

            var buffer = _reader.Read(surface, left, top, client.Width, client.Height, Pool, out var readback);
            if (buffer is null)
            {
                return false;
            }

            try
            {
                _cursor.Draw(buffer, client.Left, client.Top);
            }
            catch
            {
                buffer.Release();
                throw;
            }

            Publish(buffer, new FrameCaptureTiming(captureStartedAt, null,
                readback.GpuCopySubmitMs, readback.MapWaitMs, readback.CpuCopyMs));
            return true;
        }
        catch
        {
            // 设备丢失等错误：下次重建设备。
            ReleaseDevice();
            throw;
        }
    }

    /// <inheritdoc />
    protected override void ReleaseResources()
    {
        ReleaseDevice();
        _cursor.Dispose();
    }

    /// <summary>
    /// 计算客户区在共享表面中的位置。表面覆盖整个窗口矩形（含不可见边框），
    /// 部分系统上只覆盖可见部分，两种情况都按尺寸识别。
    /// </summary>
    private bool TryLocateClient(ID3D11Texture2D surface, Rect client, out int left, out int top)
    {
        left = top = 0;
        var width = (int)surface.Description.Width;
        var height = (int)surface.Description.Height;
        if (User32.GetWindowRect(Window, out var window) && window.Width == width && window.Height == height)
        {
            left = client.Left - window.Left;
            top = client.Top - window.Top;
            return true;
        }

        if (WindowGeometry.TryGetFrameBounds(Window, out var frame) && frame.Width == width && frame.Height == height)
        {
            left = client.Left - frame.Left;
            top = client.Top - frame.Top;
            return true;
        }

        if (!_geometryWarned)
        {
            _geometryWarned = true;
            Logger.LogWarning("DWM shared surface is {Width}x{Height}, which matches neither the window nor its frame bounds",
                width, height);
        }

        return false;
    }

    /// <summary>释放设备和读取器。</summary>
    private void ReleaseDevice()
    {
        _reader?.Dispose();
        _reader = null;
        _device?.Dispose();
        _device = null;
    }
}
