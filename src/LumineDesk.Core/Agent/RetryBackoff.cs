using LumineDesk.Core.Ports;

namespace LumineDesk.Core.Agent;

/// <summary>
/// 推理失败后的指数退避（原版 <c>RetryBackoff</c>）：0.25 秒起，每次翻倍，最多 2 秒。
/// </summary>
public sealed class RetryBackoff(IClock clock)
{
    /// <summary>首次退避时长（秒）。</summary>
    public const double InitialSeconds = 0.25;

    /// <summary>最长退避时长（秒）。</summary>
    public const double MaxSeconds = 2.0;

    /// <summary>当前退避时长（秒）。</summary>
    public double Delay { get; private set; }

    /// <summary>退避结束时刻（单调时间）。</summary>
    public double Deadline { get; private set; }

    /// <summary>延后下一次请求，返回本次退避时长。</summary>
    public double Defer()
    {
        Delay = Math.Min(Math.Max(InitialSeconds, Delay * 2), MaxSeconds);
        Deadline = clock.Now + Delay;
        return Delay;
    }

    /// <summary>清除退避。</summary>
    public void Reset()
    {
        Delay = 0;
        Deadline = 0;
    }

    /// <summary>距退避结束还剩多少秒，已结束为 0。</summary>
    public double Remaining() => Math.Max(0.0, Deadline - clock.Now);
}
