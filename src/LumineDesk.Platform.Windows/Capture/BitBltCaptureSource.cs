using System.Diagnostics;
using LumineDesk.Core.Ports;
using LumineDesk.Platform.Windows.Native;
using LumineDesk.Platform.Windows.Window;
using Microsoft.Extensions.Logging;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// BitBlt 截图：以窗口客户区 DC 为源复制到 32 位 DIB，再复制一次到池化缓冲并画上指针。
/// 部分 DirectX 游戏用这种方式会截到黑屏，可换用其他模式。
/// </summary>
public sealed class BitBltCaptureSource : PollingCaptureSource
{
    /// <summary>截图帧率。BitBlt 开销较大，取 30 帧，足够 5 Hz 观察和交接期间的画面反馈。</summary>
    public const double FramesPerSecond = 30;

    /// <summary>指针叠加。</summary>
    private readonly CursorOverlay _cursor = new();

    /// <summary>窗口客户区 DC。</summary>
    private nint _windowDc;

    /// <summary>内存 DC。</summary>
    private nint _memoryDc;

    /// <summary>DIB。</summary>
    private nint _bitmap;

    /// <summary>DIB 像素。</summary>
    private nint _bits;

    /// <summary>内存 DC 中原有的位图。</summary>
    private nint _previousBitmap;

    /// <summary>DIB 宽度。</summary>
    private int _width;

    /// <summary>DIB 高度。</summary>
    private int _height;

    /// <summary>创建并启动截图。</summary>
    public BitBltCaptureSource(nint window, IClock clock, ILogger<BitBltCaptureSource> logger)
        : base(window, FramesPerSecond, clock, logger)
    {
        Start();
    }

    /// <inheritdoc />
    protected override bool CaptureOnce()
    {
        var captureStartedAt = Clock.Now;
        if (User32.IsIconic(Window) || !WindowGeometry.TryGetClientScreenRect(Window, out var client)
                                    || client.Width <= 0 || client.Height <= 0)
        {
            return false;
        }

        EnsureSurface(client.Width, client.Height);
        if (!Gdi32.BitBlt(_memoryDc, 0, 0, _width, _height, _windowDc, 0, 0, Gdi32.SrcCopy) || !Gdi32.GdiFlush())
        {
            throw new InvalidOperationException("BitBlt failed");
        }

        var buffer = Pool.Rent(_width, _height);
        double cpuCopyMs;
        try
        {
            var copyStarted = Stopwatch.GetTimestamp();
            CaptureSourceCopy.CopyRows(_bits, _width * 4, buffer);
            cpuCopyMs = Stopwatch.GetElapsedTime(copyStarted).TotalMilliseconds;
            _cursor.Draw(buffer, client.Left, client.Top);
        }
        catch
        {
            buffer.Release();
            throw;
        }

        Publish(buffer, new FrameCaptureTiming(captureStartedAt, null, null, null, cpuCopyMs));
        return true;
    }

    /// <inheritdoc />
    protected override void ReleaseResources()
    {
        ReleaseBitmap();
        if (_memoryDc != 0)
        {
            Gdi32.DeleteDC(_memoryDc);
            _memoryDc = 0;
        }

        if (_windowDc != 0)
        {
            User32.ReleaseDC(Window, _windowDc);
            _windowDc = 0;
        }

        _cursor.Dispose();
    }

    /// <summary>准备 DC 和与客户区同尺寸的 DIB。</summary>
    private unsafe void EnsureSurface(int width, int height)
    {
        if (_windowDc == 0)
        {
            _windowDc = User32.GetDC(Window);
            if (_windowDc == 0)
            {
                throw new InvalidOperationException("Failed to get the game window DC");
            }

            _memoryDc = Gdi32.CreateCompatibleDC(_windowDc);
            if (_memoryDc == 0)
            {
                throw new InvalidOperationException("Failed to create a compatible DC");
            }
        }

        if (_bitmap != 0 && _width == width && _height == height)
        {
            return;
        }

        ReleaseBitmap();
        var header = new BitmapInfoHeader
        {
            Size = (uint)sizeof(BitmapInfoHeader),
            Width = width,
            Height = -height,
            Planes = 1,
            BitCount = 32,
        };
        _bitmap = Gdi32.CreateDIBSection(_memoryDc, &header, 0, out _bits, 0, 0);
        if (_bitmap == 0)
        {
            throw new InvalidOperationException("Failed to create the capture bitmap");
        }

        _previousBitmap = Gdi32.SelectObject(_memoryDc, _bitmap);
        _width = width;
        _height = height;
    }

    /// <summary>释放 DIB。</summary>
    private void ReleaseBitmap()
    {
        if (_bitmap == 0)
        {
            return;
        }

        Gdi32.SelectObject(_memoryDc, _previousBitmap);
        Gdi32.DeleteObject(_bitmap);
        _bitmap = 0;
        _bits = 0;
    }
}
