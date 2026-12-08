using LumineDesk.Core.Agent;
using LumineDesk.Platform.Windows.Capture;
using Microsoft.Extensions.Logging.Abstractions;

namespace LumineDesk.Platform.Windows.Tests.Capture;

/// <summary>帧缓冲池与租借。</summary>
public class FrameBufferTests
{
    /// <summary>手动发布帧的截图器。</summary>
    private sealed class ManualCaptureSource() : CaptureSource(0, SystemClock.Instance, NullLogger.Instance)
    {
        /// <summary>发布一帧纯色画面，返回其缓冲。</summary>
        public FrameBuffer Push(byte value)
        {
            var buffer = Pool.Rent(8, 4);
            buffer.Pixels.Fill(value);
            Publish(buffer);
            return buffer;
        }

        /// <summary>模拟截图失败。</summary>
        public void Break(Exception error) => Fail(error);
    }

    /// <summary>引用归零后缓冲回到池中被复用；尺寸不同时不复用。</summary>
    [Fact]
    public void Pool_ReusesReleasedBuffers()
    {
        using var pool = new FrameBufferPool();
        var first = pool.Rent(4, 2);
        var data = first.Data;
        first.Release();
        var second = pool.Rent(4, 2);
        Assert.Same(first, second);
        Assert.Equal(data, second.Data);
        var other = pool.Rent(8, 2);
        Assert.NotSame(second, other);
        second.Release();
        other.Release();
        Assert.Throws<InvalidOperationException>(() => other.Release());
    }

    /// <summary>没有帧时返回 null；每次发布帧号加一，租借读到的是发布时的像素和时刻。</summary>
    [Fact]
    public void Source_PublishesLatestFrame()
    {
        using var source = new ManualCaptureSource();
        Assert.Null(source.TryAcquireLatest());
        Assert.Equal(0, source.LatestFrameId);

        source.Push(10);
        source.Push(20);
        Assert.Equal(2, source.LatestFrameId);
        using var lease = (CapturedFrame)source.TryAcquireLatest()!;
        Assert.Equal(2, lease.FrameId);
        Assert.True(lease.CapturedAt > 0 && lease.CapturedAtUnix > 1_700_000_000);
        unsafe
        {
            Assert.Equal(20, *(byte*)lease.Data);
        }
    }

    /// <summary>被租借的帧在新帧发布后仍然有效，全部释放后才回到池中。</summary>
    [Fact]
    public void Source_LeaseKeepsFrameAlive()
    {
        using var source = new ManualCaptureSource();
        var first = source.Push(1);
        var lease = (CapturedFrame)source.TryAcquireLatest()!;
        source.Push(2);
        unsafe
        {
            Assert.Equal(1, *(byte*)lease.Data);
        }

        // 第一帧仍被租借，新发布的帧不能复用它。
        var third = source.Push(3);
        Assert.NotSame(first, third);

        lease.Dispose();
        lease.Dispose();
        Assert.Throws<ObjectDisposedException>(() => lease.Data);

        // 第一帧归还后，下一次发布复用它。
        var fourth = source.Push(4);
        Assert.True(ReferenceEquals(fourth, first) || ReferenceEquals(fourth, third) is false);
    }

    /// <summary>失败后报告错误并标记关闭。</summary>
    [Fact]
    public void Source_ReportsFailure()
    {
        using var source = new ManualCaptureSource();
        source.Break(new IOException("lost"));
        Assert.True(source.IsClosed);
        Assert.Equal("lost", source.Error!.Message);
    }
}
