using LumineDesk.Platform.Windows.Capture;

namespace LumineDesk.Platform.Windows.Tests.Capture;

/// <summary>用确定性回调时间验证限频节拍，不依赖显示器或线程调度。</summary>
public class CaptureRateLimiterTests
{
    /// <summary>测试时间戳每秒的刻度数。</summary>
    private const long Frequency = 10_000_000;

    /// <summary>不同刷新率持续回调时，高刷新率维持约 60 帧，低刷新率不再额外降频。</summary>
    [Theory]
    [InlineData(30, 300)]
    [InlineData(59.94, 599)]
    [InlineData(60, 600)]
    [InlineData(90, 600)]
    [InlineData(120, 600)]
    [InlineData(144, 600)]
    [InlineData(165, 600)]
    [InlineData(240, 600)]
    public void MaintainsTargetRateAcrossRefreshRates(double framesPerSecond, int expected)
    {
        var limiter = new CaptureRateLimiter(Frequency / 60, Frequency / 1000);
        var captured = 0;
        for (var i = 0; i < (int)(framesPerSecond * 10); i++)
        {
            var timestamp = (long)Math.Round(i * Frequency / framesPerSecond);
            if (limiter.IsDue(timestamp))
            {
                captured++;
                limiter.MarkCaptured(timestamp);
            }
        }

        Assert.InRange(captured, expected - 1, expected + 1);
    }

    /// <summary>60 Hz 的轻微提前或延后不应导致整帧漏采。</summary>
    [Fact]
    public void ToleratesSmallJitterAtSixtyHertz()
    {
        var limiter = new CaptureRateLimiter(Frequency / 60, Frequency / 1000);
        long[] jitter = [0, -4000, 3000, 500];
        for (var i = 0; i < 600; i++)
        {
            var timestamp = (long)Math.Round(i * Frequency / 60.0) + jitter[i % jitter.Length];
            Assert.True(limiter.IsDue(timestamp), $"Callback {i} was unexpectedly skipped");
            limiter.MarkCaptured(timestamp);
        }
    }

    /// <summary>提前量有界，迟到回调不会把下一次 deadline 改成实际回调时刻加间隔。</summary>
    [Fact]
    public void KeepsPhaseAfterEarlyAndLateCallbacks()
    {
        var limiter = new CaptureRateLimiter(100, 2);
        Assert.True(limiter.IsDue(0));
        Assert.True(limiter.IsDue(0)); // 没有成功处理时，检查本身不消耗首帧。
        limiter.MarkCaptured(0);
        Assert.False(limiter.IsDue(97));
        Assert.True(limiter.IsDue(98));
        limiter.MarkCaptured(98);
        Assert.False(limiter.IsDue(197));
        Assert.True(limiter.IsDue(198));
        limiter.MarkCaptured(223);
        Assert.False(limiter.IsDue(297));
        Assert.True(limiter.IsDue(298));
    }

    /// <summary>停帧很久后只接受当前帧，不连续补齐错过的处理时隙。</summary>
    [Fact]
    public void SkipsMissedSlotsWithoutBurstAfterPause()
    {
        var limiter = new CaptureRateLimiter(100, 2);
        limiter.MarkCaptured(0);
        Assert.True(limiter.IsDue(10_099));
        limiter.MarkCaptured(10_099);
        Assert.False(limiter.IsDue(10_099));
        Assert.False(limiter.IsDue(10_100));
        Assert.True(limiter.IsDue(10_198));
    }
}
