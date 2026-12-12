using System.Diagnostics;
using LumineDesk.Platform.Windows.Timing;
using Microsoft.Extensions.Logging.Abstractions;

namespace LumineDesk.Platform.Windows.Tests.Timing;

/// <summary>高精度等待。</summary>
public class HighResolutionWaiterTests
{
    /// <summary>
    /// 33 ms 的等待误差在几毫秒内（普通 Sleep 的粒度是 15.6 ms）。
    /// 结果依赖机器负载，CI 的共享 runner 上用 <c>Category!=Timing</c> 跳过。
    /// </summary>
    [Fact]
    [Trait("Category", "Timing")]
    public void Wait_IsPrecise()
    {
        using var waiter = new HighResolutionWaiter(NullLogger<HighResolutionWaiter>.Instance);
        var samples = new List<double>();
        for (var i = 0; i < 10; i++)
        {
            var started = Stopwatch.GetTimestamp();
            Assert.False(waiter.Wait(1 / 30.0, CancellationToken.None));
            samples.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }

        Assert.All(samples, elapsed => Assert.True(elapsed >= 33.0, $"woke early: {elapsed:F2} ms"));
        Assert.True(samples.Order().ElementAt(5) < 36.0, $"median too late: {string.Join(", ", samples.Select(s => s.ToString("F2")))}");
    }

    /// <summary>停止时立即返回 true；时长为 0 或负数时不等待。</summary>
    [Fact]
    public void Wait_ReturnsOnStop()
    {
        using var waiter = new HighResolutionWaiter(NullLogger<HighResolutionWaiter>.Instance);
        using var stop = new CancellationTokenSource();
        stop.CancelAfter(50);
        var started = Stopwatch.GetTimestamp();
        Assert.True(waiter.Wait(5, stop.Token));
        Assert.True(Stopwatch.GetElapsedTime(started).TotalSeconds < 1);
        Assert.True(waiter.Wait(0, stop.Token));
        Assert.False(waiter.Wait(-1, CancellationToken.None));
    }

    /// <summary>非有限时长报错，关闭后不能再用。</summary>
    [Fact]
    public void Wait_RejectsInvalidUse()
    {
        var waiter = new HighResolutionWaiter(NullLogger<HighResolutionWaiter>.Instance);
        Assert.Throws<ArgumentException>(() => waiter.Wait(double.NaN, CancellationToken.None));
        waiter.Dispose();
        Assert.Throws<ObjectDisposedException>(() => waiter.Wait(0.001, CancellationToken.None));
    }
}
