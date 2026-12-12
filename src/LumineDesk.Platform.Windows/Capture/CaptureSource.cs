using LumineDesk.Core.Ports;
using Microsoft.Extensions.Logging;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// 截图器的公共部分：保存最新一帧并按引用租借给读取方（不复制）。
/// 子类负责截取客户区、把像素写入从池中取得的缓冲，再调用 <see cref="Publish"/>。
/// </summary>
public abstract class CaptureSource : IFrameSource
{
    /// <summary>保护最新帧。</summary>
    private readonly object _frameLock = new();

    /// <summary>时钟，与 Core 的单调时间一致。</summary>
    protected readonly IClock Clock;

    /// <summary>日志。</summary>
    protected readonly ILogger Logger;

    /// <summary>最新帧，截图器持有一个引用。</summary>
    private FrameBuffer? _latest;

    /// <summary>最新帧的采集时刻。</summary>
    private double _capturedAt;

    /// <summary>最新帧的采集时刻（Unix）。</summary>
    private double _capturedAtUnix;

    /// <summary>最新帧的截图阶段计时，与像素及采集时刻一同在锁内发布。</summary>
    private FrameCaptureTiming? _captureTiming;

    /// <summary>最新帧号，从 1 开始。</summary>
    private long _frameId;

    /// <summary>截图出错。</summary>
    private volatile Exception? _error;

    /// <summary>截图已结束（窗口关闭或出错）。</summary>
    private volatile bool _closed;

    /// <summary>创建截图器。</summary>
    protected CaptureSource(nint window, IClock clock, ILogger logger)
    {
        Window = window;
        Clock = clock;
        Logger = logger;
    }

    /// <summary>目标窗口。</summary>
    protected nint Window { get; }

    /// <summary>帧缓冲池。</summary>
    protected FrameBufferPool Pool { get; } = new();

    /// <inheritdoc />
    public long LatestFrameId => Interlocked.Read(ref _frameId);

    /// <inheritdoc />
    public Exception? Error => _error;

    /// <inheritdoc />
    public bool IsClosed => _closed;

    /// <inheritdoc />
    public IFrameLease? TryAcquireLatest()
    {
        lock (_frameLock)
        {
            if (_latest is null)
            {
                return null;
            }

            _latest.AddReference();
            return new CapturedFrame(_latest, _frameId, _capturedAt, _capturedAtUnix, _captureTiming);
        }
    }

    /// <summary>
    /// 发布一帧，转移缓冲的所有权；记录此刻为采集时刻（原版在保存帧时取时间）。
    /// </summary>
    /// <param name="buffer">要发布的像素缓冲。</param>
    /// <param name="timing">真实截图的计时，未提供时不产生截图阶段指标。</param>
    protected void Publish(FrameBuffer buffer, FrameCaptureTiming? timing = null)
    {
        FrameBuffer? previous;
        lock (_frameLock)
        {
            previous = _latest;
            _latest = buffer;
            _capturedAt = Clock.Now;
            _capturedAtUnix = Clock.UnixNow;
            _captureTiming = timing is { } measured
                ? measured with { BeforePublishMs = Math.Max(0, (_capturedAt - measured.StartedAt) * 1000) }
                : null;
            Interlocked.Increment(ref _frameId);
        }

        previous?.Release();
    }

    /// <summary>截图失败，之后的读取都会报错。</summary>
    protected void Fail(Exception error)
    {
        if (_error is null)
        {
            Logger.LogError(error, "Screen capture failed");
        }

        _error ??= error;
        _closed = true;
    }

    /// <summary>截图结束（如窗口关闭）。</summary>
    protected void MarkClosed() => _closed = true;

    /// <summary>停止截图并释放资源。子类先停止自己的截图线程或会话，再调用基类。</summary>
    public virtual void Dispose()
    {
        _closed = true;
        FrameBuffer? latest;
        lock (_frameLock)
        {
            latest = _latest;
            _latest = null;
        }

        latest?.Release();
        Pool.Dispose();
        GC.SuppressFinalize(this);
    }
}
