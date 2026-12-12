using System.Text.Json;
using LumineDesk.Core.Agent;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Protocol;
using LumineDesk.Core.Tests.Fakes;

namespace LumineDesk.Core.Tests.Agent;

/// <summary>重试退避、延迟估计与错误分类。</summary>
public class TimingPolicyTests
{
    /// <summary>退避从 0.25 秒开始翻倍，最多 2 秒；reset 后从头开始。</summary>
    [Fact]
    public void RetryBackoff_DoublesUpToTwoSeconds()
    {
        var clock = new ManualClock();
        var retry = new RetryBackoff(clock);
        Assert.Equal(0, retry.Remaining());
        Assert.Equal([0.25, 0.5, 1.0, 2.0, 2.0], Enumerable.Range(0, 5).Select(_ => retry.Defer()).ToArray());
        clock.Advance(1.5);
        Assert.Equal(0.5, retry.Remaining(), 6);
        clock.Advance(1);
        Assert.Equal(0, retry.Remaining());
        retry.Reset();
        Assert.Equal(0.25, retry.Defer());
    }

    /// <summary>均值按 0.75/0.25 平滑，尾部每次衰减 10%；思考回合和异常值被忽略。</summary>
    [Fact]
    public void LatencyEstimate_SmoothsAndDecays()
    {
        var estimate = new LatencyEstimate();
        estimate.Observe(0.1);
        Assert.Equal(0.1, estimate.Seconds, 9);
        estimate.Observe(0.2);
        Assert.Equal(0.125, estimate.Mean, 9);
        Assert.Equal(0.2, estimate.Tail, 9);
        Assert.Equal(0.1625, estimate.Seconds, 9);

        estimate.Observe(5, reasoningEmitted: true);
        estimate.Observe(0);
        estimate.Observe(61);
        estimate.Observe(double.NaN);
        Assert.Equal(0.125, estimate.Mean, 9);

        estimate.Observe(0.1);
        Assert.Equal(0.18, estimate.Tail, 9);
    }

    /// <summary>模型服务异常沿用实现方的分类；解析错误只在 parse 阶段可重试；JSON/IO/超时可重试。</summary>
    [Fact]
    public void ErrorDetails_ClassifiesLikeOriginal()
    {
        var server = ErrorDetails.Classify(new ModelServerException("busy", true, "HTTPError", 409), "request");
        Assert.Equal(new ErrorDetails("HTTPError", 409, true), server);

        Assert.True(ErrorDetails.Classify(new ActionParseException("bad"), "parse").Retryable);
        Assert.False(ErrorDetails.Classify(new ActionParseException("bad"), "history").Retryable);
        Assert.True(ErrorDetails.Classify(new JsonException("bad json"), "history").Retryable);
        Assert.True(ErrorDetails.Classify(new InvalidOperationException("x", new TimeoutException()), "request").Retryable);
        var fatal = ErrorDetails.Classify(new InvalidOperationException("x"), "preprocess");
        Assert.False(fatal.Retryable);
        Assert.Equal("InvalidOperationException", fatal.ErrorType);
    }
}
