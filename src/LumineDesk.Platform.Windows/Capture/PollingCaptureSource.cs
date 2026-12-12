using System.Diagnostics;
using LumineDesk.Core.Ports;
using LumineDesk.Platform.Windows.Native;
using LumineDesk.Platform.Windows.Timing;
using LumineDesk.Platform.Windows.Window;
using Microsoft.Extensions.Logging;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// 主动轮询的截图器（BitBlt、DWM 共享表面）：在专用线程上按固定帧率截图。
/// 连续失败超过 <see cref="FailureTimeoutSeconds"/> 秒时报错。
/// </summary>
public abstract class PollingCaptureSource : CaptureSource
{
    /// <summary>连续失败多久后报错（秒），与 Core 判定帧陈旧的 2 秒一致。</summary>
    public const double FailureTimeoutSeconds = 2.0;

    /// <summary>停止信号。</summary>
    private readonly ManualResetEvent _stop = new(false);

    /// <summary>截图间隔（Stopwatch 刻度）。</summary>
    private readonly long _interval;

    /// <summary>截图线程。</summary>
    private Thread? _thread;

    /// <summary>创建截图器。</summary>
    /// <param name="window">目标窗口。</param>
    /// <param name="framesPerSecond">截图帧率。</param>
    /// <param name="clock">时钟。</param>
    /// <param name="logger">日志。</param>
    protected PollingCaptureSource(nint window, double framesPerSecond, IClock clock, ILogger logger)
        : base(window, clock, logger)
    {
        _interval = (long)(Stopwatch.Frequency / framesPerSecond);
    }

    /// <summary>启动截图线程。子类在初始化完成后调用。</summary>
    protected void Start()
    {
        _thread = new Thread(Run) { Name = $"lumine-capture-{GetType().Name}", IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>
    /// 截一帧并发布。暂时无法截图（如窗口最小化）时返回 false；出现异常表示本次失败。
    /// </summary>
    protected abstract bool CaptureOnce();

    /// <summary>截图线程主循环。</summary>
    private void Run()
    {
        // 截图线程上的窗口坐标、指针位置一律使用物理像素。
        User32.SetThreadDpiAwarenessContext(WindowGeometry.PerMonitorAwareV2);
        using var timer = new WaitableTimerHandle();
        var next = Stopwatch.GetTimestamp();
        long? failingSince = null;
        while (true)
        {
            try
            {
                CaptureOnce();
                failingSince = null;
            }
            catch (Exception exception)
            {
                failingSince ??= Stopwatch.GetTimestamp();
                Logger.LogDebug(exception, "Capture attempt failed");
                if (Stopwatch.GetElapsedTime(failingSince.Value).TotalSeconds >= FailureTimeoutSeconds)
                {
                    Fail(exception);
                    return;
                }
            }

            // 按固定节拍截图；落后时从当前时刻重新计时，不连续补帧。
            next += _interval;
            var now = Stopwatch.GetTimestamp();
            if (next <= now)
            {
                next = now;
                if (_stop.WaitOne(0))
                {
                    return;
                }

                continue;
            }

            timer.Arm((next - now) / (double)Stopwatch.Frequency);
            if (WaitHandle.WaitAny([timer, _stop]) == 1)
            {
                return;
            }
        }
    }

    /// <summary>停止截图线程并释放资源。</summary>
    public override void Dispose()
    {
        _stop.Set();
        _thread?.Join(TimeSpan.FromSeconds(2));
        ReleaseResources();
        _stop.Dispose();
        base.Dispose();
    }

    /// <summary>释放子类的截图资源（截图线程已停止）。</summary>
    protected abstract void ReleaseResources();
}
