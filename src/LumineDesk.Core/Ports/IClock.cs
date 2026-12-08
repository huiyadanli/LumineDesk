namespace LumineDesk.Core.Ports;

/// <summary>
/// 时钟。单调时间对应原版的 <c>time.perf_counter()</c> / <c>time.monotonic()</c>，Unix 时间对应 <c>time.time()</c>。
/// </summary>
public interface IClock
{
    /// <summary>单调时间（秒），只用于计算间隔。</summary>
    double Now { get; }

    /// <summary>Unix 时间戳（秒）。</summary>
    double UnixNow { get; }
}
