using LumineDesk.Core.Ports;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// 对一帧的租借，释放时归还引用（重复释放无效）。
/// </summary>
public sealed class CapturedFrame : IFrameLease, IPixelFrame
{
    /// <summary>帧缓冲。</summary>
    private readonly FrameBuffer _buffer;

    /// <summary>是否已释放。</summary>
    private int _disposed;

    /// <summary>创建租借，调用方已为它增加引用。</summary>
    internal CapturedFrame(FrameBuffer buffer, long frameId, double capturedAt, double capturedAtUnix,
        FrameCaptureTiming? captureTiming = null)
    {
        _buffer = buffer;
        FrameId = frameId;
        CapturedAt = capturedAt;
        CapturedAtUnix = capturedAtUnix;
        CaptureTiming = captureTiming;
    }

    /// <inheritdoc />
    public long FrameId { get; }

    /// <inheritdoc />
    public double CapturedAt { get; }

    /// <inheritdoc />
    public double CapturedAtUnix { get; }

    /// <inheritdoc />
    public FrameCaptureTiming? CaptureTiming { get; }

    /// <inheritdoc cref="IPixelFrame.Width" />
    public int Width => _buffer.Width;

    /// <inheritdoc cref="IPixelFrame.Height" />
    public int Height => _buffer.Height;

    /// <inheritdoc />
    public nint Data
    {
        get
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            return _buffer.Data;
        }
    }

    /// <inheritdoc />
    public int Stride => _buffer.Stride;

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _buffer.Release();
        }
    }
}
