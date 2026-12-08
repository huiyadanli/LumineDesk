using LumineDesk.App.Logging;

namespace LumineDesk.App.Tests;

/// <summary>界面日志缓冲。</summary>
public class UiLogBufferTests
{
    /// <summary>按序号增量读取；超出容量时只返回仍在缓冲中的行。</summary>
    [Fact]
    public void ReadsIncrementallyAndDropsOverflow()
    {
        var buffer = new UiLogBuffer(3);
        Assert.Empty(buffer.ReadAfter(0, out var latest));
        Assert.Equal(0, latest);

        buffer.Add(DateTime.Now, "INF", "a");
        buffer.Add(DateTime.Now, "INF", "b");
        var lines = buffer.ReadAfter(0, out latest);
        Assert.Equal(["a", "b"], lines.Select(line => line.Message));
        Assert.Equal(2, latest);

        for (var index = 0; index < 5; index++)
        {
            buffer.Add(DateTime.Now, "WRN", index.ToString());
        }

        lines = buffer.ReadAfter(latest, out latest);
        Assert.Equal(["2", "3", "4"], lines.Select(line => line.Message));
        Assert.Equal(7, latest);
        Assert.True(lines[0].IsWarning);
        Assert.Empty(buffer.ReadAfter(latest, out _));
    }
}
