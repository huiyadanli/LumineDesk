using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;

namespace LumineDesk.Core.Tests.Fakes;

/// <summary>一帧假画面。</summary>
public sealed class FakeFrame(long frameId, double capturedAt, double capturedAtUnix, int width, int height, int brightness)
    : IFrameLease
{
    /// <inheritdoc />
    public long FrameId { get; } = frameId;

    /// <inheritdoc />
    public double CapturedAt { get; } = capturedAt;

    /// <inheritdoc />
    public double CapturedAtUnix { get; } = capturedAtUnix;

    /// <inheritdoc />
    public FrameCaptureTiming? CaptureTiming { get; init; }

    /// <inheritdoc />
    public int Width { get; } = width;

    /// <inheritdoc />
    public int Height { get; } = height;

    /// <summary>亮度，用于生成签名。</summary>
    public int Brightness { get; } = brightness;

    /// <summary>是否已释放。</summary>
    public bool Disposed { get; private set; }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}

/// <summary>
/// 模拟持续采集的截图器：每次取帧都生成一帧新画面（采集时刻为当前时间）。
/// </summary>
public sealed class FakeFrames(IClock clock) : IFrameSource
{
    /// <summary>最新帧序号。</summary>
    private long _frameId;

    /// <summary>为 true 时不产生新帧，返回最后一帧（用于模拟陈旧画面）。</summary>
    public volatile bool Frozen;

    /// <summary>为 true 时没有任何帧。</summary>
    public volatile bool Empty;

    /// <summary>每帧的亮度，用于控制画面签名。</summary>
    public Func<long, int> Brightness { get; set; } = id => (int)(id % 256);

    /// <summary>生成帧附带的截图阶段计时；默认为无计时。</summary>
    public FrameCaptureTiming? CaptureTiming { get; set; }

    /// <summary>最后一帧的采集时刻。</summary>
    private double _lastCapturedAt;

    /// <summary>发出的全部帧。</summary>
    public List<FakeFrame> Issued { get; } = [];

    /// <inheritdoc />
    public long LatestFrameId => Interlocked.Read(ref _frameId);

    /// <inheritdoc />
    public Exception? Error { get; set; }

    /// <inheritdoc />
    public bool IsClosed { get; set; }

    /// <inheritdoc />
    public IFrameLease? TryAcquireLatest()
    {
        if (Empty)
        {
            return null;
        }

        lock (Issued)
        {
            long id;
            if (Frozen && _frameId > 0)
            {
                id = _frameId;
            }
            else
            {
                id = Interlocked.Increment(ref _frameId);
                _lastCapturedAt = clock.Now;
            }

            var frame = new FakeFrame(id, _lastCapturedAt, clock.UnixNow, 1920, 1080, Brightness(id))
            {
                CaptureTiming = CaptureTiming,
            };
            Issued.Add(frame);
            return frame;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }
}

/// <summary>假编码器：JPEG 为固定字节，签名由帧亮度决定。</summary>
public sealed class FakeEncoder : IFrameEncoder
{
    /// <summary>编码次数。</summary>
    public int Encoded;

    /// <inheritdoc />
    public EncodedFrame Encode(IFrameLease frame, FrameSize target)
    {
        Interlocked.Increment(ref Encoded);
        var (width, height) = target.ComputeTarget(frame.Width, frame.Height);
        return new EncodedFrame([0xFF, 0xD8, (byte)frame.FrameId, 0xFF, 0xD9], width, height, 0.1, 0.2);
    }

    /// <inheritdoc />
    public int[] ComputeSignature(IFrameLease frame)
    {
        var brightness = frame is FakeFrame fake ? fake.Brightness : 0;
        return Enumerable.Repeat(brightness, 240).ToArray();
    }
}
