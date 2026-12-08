using System.ComponentModel;
using LumineDesk.Core.Ports;
using Microsoft.Extensions.Logging;

namespace LumineDesk.Platform.Windows.Timing;

/// <summary>
/// 动作线程的高精度等待（原版 <c>ActionTimer</c>）。计时器到期唤醒线程；与停止信号同时等待，
/// 不需要原版那样每 10 ms 轮询一次。超时唤醒不会重设或延长原定的到期时间。
/// </summary>
public sealed class HighResolutionWaiter : IPreciseWaiter
{
    /// <summary>保证同一时刻只有一个等待者，并与关闭互斥。</summary>
    private readonly object _lock = new();

    /// <summary>计时器，系统不支持时为 null（退回普通等待）。</summary>
    private WaitableTimerHandle? _timer;

    /// <summary>是否已关闭。</summary>
    private bool _closed;

    /// <summary>创建等待器。</summary>
    public HighResolutionWaiter(ILogger<HighResolutionWaiter> logger)
    {
        try
        {
            _timer = new WaitableTimerHandle();
        }
        catch (Win32Exception exception)
        {
            logger.LogWarning("High-resolution action timer unavailable; using ordinary waits: {Error}", exception.Message);
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">时长不是有限数。</exception>
    /// <exception cref="ObjectDisposedException">已关闭。</exception>
    public bool Wait(double seconds, CancellationToken stop)
    {
        if (!double.IsFinite(seconds))
        {
            throw new ArgumentException("Action wait must be finite", nameof(seconds));
        }

        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (stop.IsCancellationRequested || seconds <= 0)
            {
                return stop.IsCancellationRequested;
            }

            if (_timer is null)
            {
                return stop.WaitHandle.WaitOne(TimeSpan.FromSeconds(seconds));
            }

            _timer.Arm(seconds);
            var signaled = WaitHandle.WaitAny([_timer, stop.WaitHandle]);
            return signaled == 1 || stop.IsCancellationRequested;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            _closed = true;
            _timer?.Dispose();
            _timer = null;
        }
    }
}
