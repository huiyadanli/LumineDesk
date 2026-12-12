using System.Diagnostics;
using LumineDesk.Core.Ports;
using LumineDesk.Platform.Windows.Native;
using LumineDesk.Platform.Windows.Window;
using Microsoft.Extensions.Logging;
using Vortice.Direct3D11;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// Windows.Graphics.Capture 截图（默认模式）：截取游戏窗口并由系统画上指针（与原版 cursor_capture=True 一致），
/// 在 GPU 上裁出客户区后回读一次。HDR 模式先用 compute shader 转为 SDR。帧在系统线程池上到达。
/// </summary>
public sealed class WgcCaptureSource : CaptureSource
{
    /// <summary>目标处理间隔：约 60 帧，避免高刷新率显示器上每帧都回读。</summary>
    private static readonly long TargetInterval = Stopwatch.Frequency / 60;

    /// <summary>保护 D3D 上下文和截图会话。</summary>
    private readonly object _lock = new();

    /// <summary>是否截取 HDR。</summary>
    private readonly bool _hdr;

    /// <summary>D3D 设备。</summary>
    private readonly ID3D11Device _device;

    /// <summary>WinRT 设备。</summary>
    private readonly IDirect3DDevice _winRtDevice;

    /// <summary>纹理读取器。</summary>
    private readonly TextureReader _reader;

    /// <summary>截图项。</summary>
    private readonly GraphicsCaptureItem _item;

    /// <summary>帧池。</summary>
    private readonly Direct3D11CaptureFramePool _framePool;

    /// <summary>截图会话。</summary>
    private readonly GraphicsCaptureSession _session;

    /// <summary>像素格式。</summary>
    private readonly DirectXPixelFormat _format;

    /// <summary>HDR 转换器（HDR 模式）。</summary>
    private readonly HdrToSdrConverter? _converter;

    /// <summary>帧池尺寸。</summary>
    private SizeInt32 _poolSize;

    /// <summary>按累计节拍选择处理帧，允许 1 ms 的回调抖动，不随实际处理时刻漂移。</summary>
    private readonly CaptureRateLimiter _rateLimiter = new(TargetInterval, Stopwatch.Frequency / 1000);

    /// <summary>是否已停止。</summary>
    private bool _stopped;

    /// <summary>是否已提示过客户区超出画面。</summary>
    private bool _geometryWarned;

    /// <summary>开始截图。</summary>
    /// <param name="window">目标窗口。</param>
    /// <param name="hdr">是否按 HDR 截取并转换为 SDR。</param>
    /// <param name="clock">时钟。</param>
    /// <param name="logger">日志。</param>
    /// <exception cref="NotSupportedException">系统不支持 WGC。</exception>
    public WgcCaptureSource(nint window, bool hdr, IClock clock, ILogger<WgcCaptureSource> logger)
        : base(window, clock, logger)
    {
        if (!GraphicsCaptureSession.IsSupported())
        {
            throw new NotSupportedException("Windows.Graphics.Capture is not supported on this system");
        }

        _hdr = hdr;
        _device = D3D11Devices.CreateDevice();
        try
        {
            _winRtDevice = D3D11Devices.CreateWinRtDevice(_device);
            _reader = new TextureReader(_device);
            _item = GraphicsCaptureItems.CreateForWindow(window);
            _poolSize = _item.Size;
            _format = hdr ? DirectXPixelFormat.R16G16B16A16Float : DirectXPixelFormat.B8G8R8A8UIntNormalized;
            _converter = hdr ? new HdrToSdrConverter(_device) : null;
            _framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(_winRtDevice, _format, 2, _poolSize);
            _session = _framePool.CreateCaptureSession(_item);

            // 模型训练时的画面带指针，必须开启。
            _session.IsCursorCaptureEnabled = true;
            TryDisableBorder();

            _item.Closed += OnItemClosed;
            _framePool.FrameArrived += OnFrameArrived;
            _session.StartCapture();
        }
        catch
        {
            ReleaseAll();
            throw;
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        lock (_lock)
        {
            ReleaseAll();
        }

        base.Dispose();
    }

    /// <summary>新帧到达：裁出客户区并发布。</summary>
    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        // 在等待截图锁之前开始计时；源帧的 QPC 时刻按这对时间点换算到注入的会话时钟。
        var callbackStarted = Stopwatch.GetTimestamp();
        var captureStartedAt = Clock.Now;
        lock (_lock)
        {
            if (_stopped)
            {
                return;
            }

            try
            {
                using var frame = sender.TryGetNextFrame();
                if (frame is null)
                {
                    return;
                }

                // 窗口尺寸变化后重建帧池，丢弃这一帧。
                var size = frame.ContentSize;
                if (size.Width != _poolSize.Width || size.Height != _poolSize.Height)
                {
                    if (size.Width > 0 && size.Height > 0)
                    {
                        _poolSize = size;
                        _framePool.Recreate(_winRtDevice, _format, 2, size);
                    }

                    return;
                }

                var now = Stopwatch.GetTimestamp();
                if (!_rateLimiter.IsDue(now))
                {
                    return;
                }

                var sourceFrameAt = captureStartedAt +
                    (frame.SystemRelativeTime.TotalSeconds - callbackStarted / (double)Stopwatch.Frequency);
                FrameReadbackTiming readback = default;
                var buffer = WindowGeometry.InPhysicalPixels(() => ReadClient(frame, out readback));
                if (buffer is null)
                {
                    return;
                }

                Publish(buffer, new FrameCaptureTiming(captureStartedAt, sourceFrameAt,
                    readback.GpuCopySubmitMs, readback.MapWaitMs, readback.CpuCopyMs));
                _rateLimiter.MarkCaptured(now);
            }
            catch (Exception exception)
            {
                Fail(exception);
                StopSession();
            }
        }
    }

    /// <summary>从帧中裁出客户区。窗口最小化或客户区不在画面内时返回 null。</summary>
    private FrameBuffer? ReadClient(Direct3D11CaptureFrame frame, out FrameReadbackTiming timing)
    {
        timing = default;
        if (User32.IsIconic(Window) || !WindowGeometry.TryGetClientScreenRect(Window, out var client)
                                    || !WindowGeometry.TryGetFrameBounds(Window, out var bounds))
        {
            return null;
        }

        using var texture = D3D11Devices.GetTexture(frame.Surface);
        var source = _converter is null ? texture : _converter.Convert(texture);
        var buffer = _reader.Read(source, client.Left - bounds.Left, client.Top - bounds.Top, client.Width, client.Height,
            Pool, out timing);
        if (buffer is null && !_geometryWarned)
        {
            _geometryWarned = true;
            Logger.LogWarning("The client area {Client} lies outside the captured window frame {Bounds}", client, bounds);
        }

        return buffer;
    }

    /// <summary>窗口关闭，截图结束。</summary>
    private void OnItemClosed(GraphicsCaptureItem sender, object args)
    {
        MarkClosed();
        lock (_lock)
        {
            StopSession();
        }
    }

    /// <summary>关闭系统绘制的黄色边框（Windows 11 起支持，不支持时忽略）。</summary>
    private void TryDisableBorder()
    {
        try
        {
            _session.IsBorderRequired = false;
        }
        catch (Exception exception)
        {
            Logger.LogDebug(exception, "Cannot disable the capture border");
        }
    }

    /// <summary>停止截图会话（在锁内调用）。</summary>
    private void StopSession()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        if (_framePool is not null)
        {
            _framePool.FrameArrived -= OnFrameArrived;
        }

        if (_item is not null)
        {
            _item.Closed -= OnItemClosed;
        }

        _session?.Dispose();
        _framePool?.Dispose();
    }

    /// <summary>释放全部资源（在锁内或构造失败时调用）。</summary>
    private void ReleaseAll()
    {
        StopSession();
        _converter?.Dispose();
        _reader?.Dispose();
        (_winRtDevice as IDisposable)?.Dispose();
        _device.Dispose();
    }
}
